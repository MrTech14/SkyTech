using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SkyTech.Core;

/// <summary>
/// Conversazione a turni con Claude o con un servizio che usa il formato di OpenAI: niente audio in diretta.
/// La voce viene trascritta a parte, lo schermo parte insieme a ogni richiesta.
/// </summary>
public sealed class TurnLive(Settings s, Service service, string key, string model, Func<byte[], CancellationToken, Task<string>>? hear = null, Func<string, CancellationToken, Task<byte[]>>? speak = null, Action<string>? picked = null, HttpMessageHandler? handler = null, Func<CancellationToken, Task>? wake = null) : LiveClient(new Uri(service.Address), key)
{
	private readonly int MaxMessages = service.Home ? 14 : 40;

	private readonly int MaxImages = service.Home ? 1 : 2;

	private readonly HttpClient _http = new HttpClient(handler ?? new SocketsHttpHandler
	{
		PooledConnectionLifetime = TimeSpan.FromMinutes(10L)
	})
	{
		// Sul PC la prima risposta aspetta che il modello entri in memoria.
		Timeout = TimeSpan.FromSeconds(service.Home ? 180L : 90L)
	};

	private readonly Lock _gate = new Lock();

	private readonly CancellationTokenSource _life = new CancellationTokenSource();

	private readonly List<JsonObject> _history = new List<JsonObject>();

	private readonly List<(ToolCall Call, JsonObject Result, Frame? View)> _results = new List<(ToolCall, JsonObject, Frame?)>();

	private readonly HashSet<string> _pending = new HashSet<string>();

	private CancellationTokenSource? _turn;

	private Frame? _view;

	private Ear? _ear;

	private string _model = model;

	/// <summary>Il modello non accetta immagini: lavora con l'elenco degli elementi.</summary>
	private bool _blind;

	/// <summary>Il modello non conosce le opzioni di ragionamento.</summary>
	private bool _plain;

	public override int MicRate => 16000;

	public override bool Streams => false;

	public override (int W, int H) Space(Frame f)
	{
		return service.Home ? (W: 1000, H: 1000) : (W: f.Width, H: f.Height);
	}

	public override async Task ConnectAsync(CancellationToken ct)
	{
		using CancellationTokenSource cap = CancellationTokenSource.CreateLinkedTokenSource(ct, _life.Token);
		cap.CancelAfter(TimeSpan.FromSeconds(service.Home ? 30L : 12L));
		if (wake != null)
		{
			await wake(cap.Token);
		}
		bool open = _model.Length == 0;
		_model = await Services.ModelAsync(_http, service, Key, _model, cap.Token);
		if (open)
		{
			picked?.Invoke(_model);
		}
		OnReady();
	}

	public override void SendFrame(Frame f)
	{
		_view = f;
	}

	public override void SendText(string text)
	{
		Fresh(text);
	}

	public override void SendAudio(ReadOnlySpan<byte> pcm)
	{
		if (hear != null)
		{
			_ear ??= new Ear(MicRate, (byte[] wav) => Task.Run(() => HeardAsync(wav)), (double)((s.EndMs > 0) ? (s.EndMs + 70) : s.PauseMs) / 1000.0, 30.0, OnSpeech);
			_ear.Feed(pcm);
		}
	}

	private async Task HeardAsync(byte[] wav)
	{
		try
		{
			string said = await hear(wav, _life.Token);
			if (said.Any(char.IsLetterOrDigit))
			{
				OnUserText(said);
				Fresh(said);
			}
		}
		catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is JsonException)
		{
		}
	}

	/// <summary>Parole nuove della persona: ciò che era in corso si ferma, ma resta nella conversazione.</summary>
	private void Fresh(string text)
	{
		List<string> dropped;
		using (_gate.EnterScope())
		{
			_turn?.Cancel();
			dropped = _pending.ToList();
			foreach (string id in dropped)
			{
				_results.Add((new ToolCall(id, "", new JsonObject()), new JsonObject { ["error"] = "stopped: the user spoke" }, null));
			}
			_pending.Clear();
			Flush();
			_history.Add(User(text, _view));
			if (Instant.IsStop(text))
			{
				_turn = null;
			}
			else
			{
				Go();
			}
		}
		if (dropped.Count > 0)
		{
			OnCancelled(dropped);
		}
	}

	public override void SendResult(ToolCall call, JsonObject result, Frame? view)
	{
		bool finished;
		using (_gate.EnterScope())
		{
			if (!_pending.Remove(call.Id))
			{
				return;
			}
			_results.Add((call, result, view));
			if (_pending.Count > 0)
			{
				return;
			}
			// Dopo "done" non serve un altro giro: costerebbe un secondo e del denaro.
			finished = _results.All(((ToolCall Call, JsonObject Result, Frame? View) r) => r.Call.Name == "done" && r.Result["error"] == null);
			Flush();
			if (!finished)
			{
				Go();
			}
		}
		if (finished)
		{
			SpeakAsync(call.Args["summary"]?.ToString() ?? "");
			OnTurnDone();
		}
	}

	private void Go()
	{
		CancellationTokenSource turn = CancellationTokenSource.CreateLinkedTokenSource(_life.Token);
		_turn = turn;
		Task.Run(() => RunAsync(turn.Token));
	}

	private async Task RunAsync(CancellationToken ct)
	{
		for (int attempt = 0; ; attempt++)
		{
			string why;
			try
			{
				await TurnAsync(ct);
				return;
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				return;
			}
			catch (HttpRequestException ex)
			{
				why = ex.Message;
				bool bad = ex.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity or HttpStatusCode.NotFound;
				if (bad && !_plain && Regex.IsMatch(why, "effort|thinking|output_config|reasoning", RegexOptions.IgnoreCase))
				{
					_plain = true;
					continue;
				}
				if (bad && !_blind && Regex.IsMatch(why, "image|vision|multimodal|content.*(string|str)", RegexOptions.IgnoreCase))
				{
					_blind = true;
					continue;
				}
				if (attempt == 0 && (ex.StatusCode == null || (int)ex.StatusCode >= 500))
				{
					await Task.Delay(900);
					continue;
				}
			}
			catch (Exception ex) when (ex is IOException || ex is JsonException || ex is OperationCanceledException)
			{
				why = ex.Message;
				if (attempt == 0)
				{
					continue;
				}
			}
			OnClosed(why);
			return;
		}
	}

	private async Task TurnAsync(CancellationToken ct)
	{
		JsonObject body;
		using (_gate.EnterScope())
		{
			Trim();
			body = Body();
		}
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, service.Address + (service.Claude ? "/messages" : "/chat/completions"));
		service.Authorize(req, Key);
		req.Content = JsonContent.Create(body);
		using HttpResponseMessage res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
		if (!res.IsSuccessStatusCode)
		{
			throw new HttpRequestException((int)res.StatusCode + " " + Services.Reason(await res.Content.ReadAsStringAsync(ct)), null, res.StatusCode);
		}
		using StreamReader reader = new StreamReader(await res.Content.ReadAsStreamAsync(ct));
		(JsonObject message, List<ToolCall> calls, string text) = service.Claude ? await ClaudeAsync(reader, ct) : await OthersAsync(reader, ct);
		using (_gate.EnterScope())
		{
			ct.ThrowIfCancellationRequested();
			_history.Add(message);
			foreach (ToolCall call in calls)
			{
				_pending.Add(call.Id);
			}
		}
		foreach (ToolCall call in calls)
		{
			OnCall(call);
		}
		if (calls.Count == 0)
		{
			SpeakAsync(text);
			OnTurnDone();
		}
	}

	private JsonObject Body()
	{
		string system = service.Home ? Tools.Brief(s) : Tools.Instructions(s, OpenAILive.Coords);
		JsonArray tools = new JsonArray();
		foreach (JsonNode t in service.Home ? Tools.Few() : Tools.Declarations("pixel in the latest screen image"))
		{
			JsonNode schema = t["parameters"].DeepClone();
			JsonObject tool = new JsonObject
			{
				["name"] = t["name"].ToString(),
				["description"] = t["description"].ToString(),
				[service.Claude ? "input_schema" : "parameters"] = schema
			};
			tools.Add((JsonNode)(service.Claude ? tool : new JsonObject { ["type"] = "function", ["function"] = tool }));
		}
		JsonArray messages = new JsonArray();
		JsonObject body = new JsonObject
		{
			["model"] = _model,
			["stream"] = true,
			["tools"] = tools,
			["messages"] = messages
		};
		if (service.Claude)
		{
			body["max_tokens"] = 4096;
			body["system"] = new JsonArray((JsonNode)new JsonObject
			{
				["type"] = "text",
				["text"] = system,
				["cache_control"] = new JsonObject { ["type"] = "ephemeral" }
			});
			if (!_plain)
			{
				body["output_config"] = new JsonObject { ["effort"] = (s.Thinking == Thinking.Ragionato) ? "medium" : "low" };
				if (s.Thinking == Thinking.Veloce && _model.Contains("haiku"))
				{
					body["thinking"] = new JsonObject { ["type"] = "disabled" };
				}
			}
		}
		else
		{
			messages.Add((JsonNode)new JsonObject { ["role"] = "system", ["content"] = system });
		}
		foreach (JsonObject m in _history)
		{
			messages.Add(m.DeepClone());
		}
		return body;
	}

	private JsonObject User(string text, Frame? view)
	{
		JsonArray content = new JsonArray();
		if (view != null)
		{
			content.Add(Image(view));
		}
		content.Add((JsonNode)new JsonObject { ["type"] = "text", ["text"] = text });
		return new JsonObject { ["role"] = "user", ["content"] = content };
	}

	private JsonNode Image(Frame f)
	{
		string data = Convert.ToBase64String(f.Jpeg);
		return service.Claude
			? new JsonObject { ["type"] = "image", ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = "image/jpeg", ["data"] = data } }
			: new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = "data:image/jpeg;base64," + data } };
	}

	/// <summary>Mette nella conversazione i risultati raccolti. Lo schermo accompagna solo l'ultimo: gli altri sono già vecchi.</summary>
	private void Flush()
	{
		if (_results.Count == 0)
		{
			return;
		}
		Frame? view = _results.LastOrDefault(((ToolCall Call, JsonObject Result, Frame? View) r) => r.View != null).View;
		_view = view ?? _view;
		if (service.Claude)
		{
			JsonArray blocks = new JsonArray();
			foreach ((ToolCall call, JsonObject result, Frame? _) in _results)
			{
				blocks.Add((JsonNode)new JsonObject { ["type"] = "tool_result", ["tool_use_id"] = call.Id, ["content"] = result.ToJsonString() });
			}
			if (view != null)
			{
				blocks.Add(Image(view));
			}
			_history.Add(new JsonObject { ["role"] = "user", ["content"] = blocks });
		}
		else
		{
			foreach ((ToolCall call, JsonObject result, Frame? _) in _results)
			{
				_history.Add(new JsonObject { ["role"] = "tool", ["tool_call_id"] = call.Id, ["content"] = result.ToJsonString() });
			}
			if (view != null && !_blind)
			{
				_history.Add(User("[the screen now]", view));
			}
		}
		_results.Clear();
	}

	/// <summary>Toglie gli schermi vecchi e, se la conversazione è lunga, i primi scambi.</summary>
	private void Trim()
	{
		if (_history.Count > MaxMessages)
		{
			// Si taglia solo prima di una frase della persona: un risultato senza la sua chiamata verrebbe rifiutato.
			int start = _history.FindIndex(_history.Count - MaxMessages / 2, (JsonObject m) => m["role"]?.ToString() == "user" && m["content"] is JsonArray c && c.All((JsonNode b) => b["type"]?.ToString() != "tool_result") && c.Any((JsonNode b) => b["type"]?.ToString() == "text" && b["text"]?.ToString() != "[the screen now]"));
			if (start > 0)
			{
				_history.RemoveRange(0, start);
			}
		}
		int images = 0;
		for (int i = _history.Count - 1; i >= 0; i--)
		{
			if (_history[i]["content"] is not JsonArray content)
			{
				continue;
			}
			for (int n = content.Count - 1; n >= 0; n--)
			{
				if (content[n]["type"]?.ToString().StartsWith("image") == true && (_blind || ++images > MaxImages))
				{
					content.RemoveAt(n);
				}
			}
			if (content.Count == 0)
			{
				content.Add((JsonNode)new JsonObject { ["type"] = "text", ["text"] = "[older screen]" });
			}
			if (_blind && !service.Claude && _history[i]["role"]?.ToString() == "user")
			{
				_history[i]["content"] = string.Concat(content.Select((JsonNode b) => b["text"]?.ToString()));
			}
		}
	}

	private static async IAsyncEnumerable<JsonNode> EventsAsync(StreamReader reader, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
	{
		while (await reader.ReadLineAsync(ct) is string line)
		{
			if (line.StartsWith("data:", StringComparison.Ordinal) && line.AsSpan(5).Trim() is not "[DONE]" && JsonNode.Parse(line.Substring(5)) is JsonNode json)
			{
				if (json["error"] != null)
				{
					throw new HttpRequestException("500 " + Services.Reason(json.ToJsonString()), null, HttpStatusCode.InternalServerError);
				}
				yield return json;
			}
		}
	}

	private async Task<(JsonObject, List<ToolCall>, string)> ClaudeAsync(StreamReader reader, CancellationToken ct)
	{
		// I blocchi di ragionamento vanno restituiti identici, altrimenti la richiesta dopo viene rifiutata.
		SortedDictionary<int, JsonObject> blocks = new SortedDictionary<int, JsonObject>();
		Dictionary<int, StringBuilder> inputs = new Dictionary<int, StringBuilder>();
		StringBuilder text = new StringBuilder();
		await foreach (JsonNode e in EventsAsync(reader, ct))
		{
			int index = e["index"]?.GetValue<int>() ?? 0;
			if (e["type"]?.ToString() == "content_block_start")
			{
				blocks[index] = (JsonObject)e["content_block"].DeepClone();
				continue;
			}
			if (e["type"]?.ToString() != "content_block_delta" || !blocks.TryGetValue(index, out JsonObject block))
			{
				continue;
			}
			JsonNode delta = e["delta"];
			switch (delta["type"]?.ToString())
			{
			case "text_delta":
				block["text"] = block["text"]?.ToString() + delta["text"];
				text.Append(delta["text"]);
				OnReplyText(delta["text"].ToString());
				break;
			case "input_json_delta":
				if (!inputs.TryGetValue(index, out StringBuilder input))
				{
					inputs[index] = input = new StringBuilder();
				}
				input.Append(delta["partial_json"]);
				break;
			case "thinking_delta":
				block["thinking"] = block["thinking"]?.ToString() + delta["thinking"];
				break;
			case "signature_delta":
				block["signature"] = delta["signature"]?.ToString();
				break;
			}
		}
		List<ToolCall> calls = new List<ToolCall>();
		JsonArray content = new JsonArray();
		foreach ((int index, JsonObject block) in blocks)
		{
			if (block["type"]?.ToString() == "tool_use")
			{
				JsonObject args = Args(inputs.TryGetValue(index, out StringBuilder input) ? input.ToString() : "");
				block["input"] = args.DeepClone();
				calls.Add(new ToolCall(block["id"].ToString(), block["name"].ToString(), args));
			}
			else if (block["type"]?.ToString() == "text" && string.IsNullOrWhiteSpace(block["text"]?.ToString()))
			{
				continue;
			}
			content.Add((JsonNode)block);
		}
		if (content.Count == 0)
		{
			content.Add((JsonNode)new JsonObject { ["type"] = "text", ["text"] = "." });
		}
		return (new JsonObject { ["role"] = "assistant", ["content"] = content }, calls, text.ToString());
	}

	/// <summary>I modelli piccoli a volte scrivono l'azione come testo invece di usare lo strumento.</summary>
	private static (string Name, JsonObject Args)? Loose(string text)
	{
		int from = text.IndexOf('{');
		int to = text.LastIndexOf('}');
		try
		{
			if (from < 0 || to < from || JsonNode.Parse(text.Substring(from, to - from + 1)) is not JsonObject o)
			{
				return null;
			}
			if (o["do"] != null)
			{
				return ("act", new JsonObject { ["steps"] = new JsonArray(o.DeepClone()) });
			}
			if ((o["arguments"] ?? o["parameters"]) is JsonObject args && o["name"] != null)
			{
				return (o["name"].ToString(), args);
			}
			return (o["steps"] != null) ? ("act", o) : ((o["status"] != null) ? ("done", o) : null);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private async Task<(JsonObject, List<ToolCall>, string)> OthersAsync(StreamReader reader, CancellationToken ct)
	{
		List<(string Id, string Name, StringBuilder Args)> parts = new List<(string, string, StringBuilder)>();
		StringBuilder text = new StringBuilder();
		await foreach (JsonNode e in EventsAsync(reader, ct))
		{
			JsonNode delta = ((e["choices"] as JsonArray)?.Count > 0) ? e["choices"][0]["delta"] : null;
			string said = delta?["content"]?.ToString();
			if (!string.IsNullOrEmpty(said))
			{
				text.Append(said);
				if (!service.Home)
				{
					OnReplyText(said);
				}
			}
			foreach (JsonNode c in (delta?["tool_calls"] as JsonArray) ?? new JsonArray())
			{
				int index = c["index"]?.GetValue<int>() ?? parts.Count;
				while (parts.Count <= index)
				{
					parts.Add(("", "", new StringBuilder()));
				}
				(string id, string name, StringBuilder args) = parts[index];
				args.Append(c["function"]?["arguments"]);
				parts[index] = ((id.Length > 0) ? id : (c["id"]?.ToString() ?? ""), (name.Length > 0) ? name : (c["function"]?["name"]?.ToString() ?? ""), args);
			}
		}
		if (service.Home && text.Length > 0)
		{
			if (parts.Count == 0 && Loose(text.ToString()) is (string tool, JsonObject written))
			{
				parts.Add(("t" + Guid.NewGuid().ToString("N").Substring(0, 8), tool, new StringBuilder(written.ToJsonString())));
				text.Clear();
			}
			else
			{
				OnReplyText(text.ToString());
			}
		}
		JsonObject message = new JsonObject { ["role"] = "assistant", ["content"] = text.ToString() };
		List<ToolCall> calls = new List<ToolCall>();
		JsonArray list = new JsonArray();
		foreach ((string known, string name, StringBuilder raw) in parts.Where(((string Id, string Name, StringBuilder Args) p) => p.Name.Length > 0))
		{
			string id = (known.Length > 0) ? known : ("call_" + Guid.NewGuid().ToString("N").Substring(0, 12));
			JsonObject args = Args(raw.ToString());
			calls.Add(new ToolCall(id, name, args));
			list.Add((JsonNode)new JsonObject { ["id"] = id, ["type"] = "function", ["function"] = new JsonObject { ["name"] = name, ["arguments"] = args.ToJsonString() } });
		}
		if (list.Count > 0)
		{
			message["tool_calls"] = list;
		}
		return (message, calls, text.ToString());
	}

	private static JsonObject Args(string json)
	{
		try
		{
			return (JsonNode.Parse(json) as JsonObject) ?? new JsonObject();
		}
		catch (JsonException)
		{
			return new JsonObject();
		}
	}

	private async Task SpeakAsync(string text)
	{
		if (speak == null || !s.SpeakReplies || string.IsNullOrWhiteSpace(text))
		{
			return;
		}
		try
		{
			byte[] sound = await speak(text, _life.Token);
			if (sound.Length > 0)
			{
				OnReplyAudio(sound);
			}
		}
		catch (Exception)
		{
			// Il testo si vede comunque nel pannello.
		}
	}

	protected override void Authorize(ClientWebSocketOptions o)
	{
	}

	protected override void Begin()
	{
	}

	protected override void Handle(JsonObject m)
	{
	}

	public override ValueTask DisposeAsync()
	{
		_life.Cancel();
		_http.Dispose();
		GC.SuppressFinalize(this);
		return ValueTask.CompletedTask;
	}
}
