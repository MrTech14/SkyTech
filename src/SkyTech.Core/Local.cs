using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace SkyTech.Core;

/// <summary>L'intelligenza artificiale dentro il PC, attraverso Ollama: gratis, senza chiave e senza Internet.</summary>
/// <param name="patience">Quanto aspettare la prova della voce, primo caricamento compreso.</param>
public sealed class Local(HttpMessageHandler? handler = null, Action<string>? log = null, TimeSpan? patience = null) : IDisposable
{
	private const string Root = "http://127.0.0.1:11434";

	public static readonly Service Service = new Service("Ollama", Root + "/v1", Home: true);

	/// <summary>Il più piccolo che vede lo schermo e sa usare gli strumenti.</summary>
	public const string Eyes = "qwen3-vl:2b-instruct";

	/// <summary>Trascrive la voce, anche in italiano e in arabo.</summary>
	public const string Hearing = "lfm3-audio:latest";

	/// <summary>Lo stesso modello con più memoria: quella predefinita non basta per istruzioni, schermo ed elenco dei pulsanti.</summary>
	public const string Mine = "skytech-locale";

	/// <summary>
	/// Quello che ascolta, con un limite: senza, su un silenzio può scrivere all'infinito.
	/// Lavora sul processore, così non scaccia dalla scheda video quello che vede.
	/// </summary>
	public const string Voice = "skytech-voce";

	private readonly HttpClient _http = new HttpClient(handler ?? new SocketsHttpHandler())
	{
		Timeout = Timeout.InfiniteTimeSpan
	};

	public async Task<bool> RunsAsync(CancellationToken ct)
	{
		using CancellationTokenSource cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cap.CancelAfter(TimeSpan.FromSeconds(2L));
		try
		{
			using HttpResponseMessage res = await _http.GetAsync(Root + "/api/version", cap.Token);
			return res.IsSuccessStatusCode;
		}
		catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
		{
			return false;
		}
	}

	/// <summary>Scarica ciò che manca e prova la voce.</summary>
	/// <param name="wanted">Modello scelto dalla persona; vuoto: uno adatto già presente, altrimenti il più piccolo.</param>
	/// <param name="step">Che cosa sta scaricando e a che punto è, da 0 a 1; senza nome mentre prova la voce.</param>
	/// <returns>Il modello usato e quello che ascolta, vuoto se su questo PC la voce non funziona.</returns>
	public async Task<(string Model, string Ear)> PrepareAsync(string wanted, Action<string, double> step, CancellationToken ct)
	{
		List<string> have = (from m in ((await _http.GetFromJsonAsync<JsonObject>(Root + "/api/tags", ct))?["models"] as JsonArray) ?? new JsonArray()
			select m?["name"]?.ToString() ?? "").ToList();
		string eyes = (wanted.Length > 0) ? wanted : (have.Where((string m) => m.StartsWith("qwen3-vl:") && m.Contains("instruct")).Order().FirstOrDefault() ?? Eyes);
		if (!have.Contains(eyes.Contains(':') ? eyes : (eyes + ":latest")))
		{
			await StreamAsync("/api/pull", new JsonObject { ["model"] = eyes }, (double p) => step(eyes, p), ct);
		}
		await StreamAsync("/api/create", new JsonObject
		{
			["model"] = Mine,
			["from"] = eyes,
			["parameters"] = new JsonObject { ["num_ctx"] = 8192, ["temperature"] = 0.2 }
		}, null, ct);
		try
		{
			if (!have.Contains(Hearing))
			{
				await StreamAsync("/api/pull", new JsonObject { ["model"] = Hearing }, (double p) => step(Hearing, p), ct);
			}
			step("", 1.0);
			await StreamAsync("/api/create", new JsonObject
			{
				["model"] = Voice,
				["from"] = Hearing,
				["parameters"] = new JsonObject { ["num_predict"] = 200, ["temperature"] = 0, ["num_gpu"] = 0 }
			}, null, ct);
			using CancellationTokenSource cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
			cap.CancelAfter(patience ?? TimeSpan.FromSeconds(90L));
			Stopwatch clock = Stopwatch.StartNew();
			await new Ears(Service.Address, "", Voice).HearAsync(_http, Ear.Wav(new byte[48000], 16000), "", "", cap.Token);
			log?.Invoke($"voce sul PC: risponde in {clock.ElapsedMilliseconds} ms");
			return (eyes, Voice);
		}
		catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
		{
			// Ollama vecchio, o modello non adatto a questo PC: resta la scrittura.
			log?.Invoke("voce sul PC: " + ((ex is OperationCanceledException) ? "nessuna risposta in tempo" : ex.Message));
			return (eyes, "");
		}
	}

	/// <summary>Carica i modelli in memoria appena si apre la sessione, così il primo comando non aspetta.</summary>
	public async Task WarmAsync(CancellationToken ct)
	{
		foreach (string model in new string[2] { Mine, Voice })
		{
			try
			{
				using HttpResponseMessage res = await _http.PostAsJsonAsync(Root + "/api/generate", new JsonObject { ["model"] = model, ["keep_alive"] = "30m" }, ct);
			}
			catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException)
			{
				return;
			}
		}
	}

	private async Task StreamAsync(string path, JsonObject body, Action<double>? progress, CancellationToken ct)
	{
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, Root + path)
		{
			Content = JsonContent.Create(body)
		};
		using HttpResponseMessage res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
		if (!res.IsSuccessStatusCode)
		{
			throw new HttpRequestException(Services.Reason(await res.Content.ReadAsStringAsync(ct)), null, res.StatusCode);
		}
		using StreamReader reader = new StreamReader(await res.Content.ReadAsStreamAsync(ct));
		Dictionary<string, (long Done, long Total)> pieces = new Dictionary<string, (long, long)>();
		while (await reader.ReadLineAsync(ct) is string line)
		{
			if (line.Length == 0 || JsonNode.Parse(line) is not JsonObject e)
			{
				continue;
			}
			if (e["error"] != null)
			{
				throw new HttpRequestException(Services.Reason(line), null, HttpStatusCode.BadRequest);
			}
			if (progress != null && e["digest"] != null && e["total"] != null)
			{
				pieces[e["digest"].ToString()] = (e["completed"]?.GetValue<long>() ?? 0L, e["total"].GetValue<long>());
				progress((double)pieces.Values.Sum(((long Done, long Total) p) => p.Done) / (double)Math.Max(1L, pieces.Values.Sum(((long Done, long Total) p) => p.Total)));
			}
		}
	}

	public void Dispose()
	{
		_http.Dispose();
	}
}
