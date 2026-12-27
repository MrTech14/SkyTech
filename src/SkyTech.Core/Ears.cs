using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace SkyTech.Core;

/// <summary>Chi trascrive la voce. Claude e molti altri leggono solo testo e immagini: allora ascolta un altro servizio di cui c'è la chiave.</summary>
/// <param name="Address">Vuoto per Gemini, altrimenti l'indirizzo di un servizio con il formato di OpenAI.</param>
public sealed record Ears(string Address, string Key, string Model)
{
	public static Ears? For(Settings s, string key, string gemini, string openai)
	{
		if (s.Provider == Provider.Local)
		{
			// Chi sceglie il proprio PC non vuole che la voce vada altrove, anche se c'è un'altra chiave.
			return (s.LocalEar.Length > 0) ? new Ears(Local.Service.Address, "", s.LocalEar) : null;
		}
		if (s.Provider == Provider.Other && s.OtherAddress.Contains("groq.com"))
		{
			return new Ears(s.OtherAddress, key, "whisper-large-v3-turbo");
		}
		if (s.Provider == Provider.OpenAI)
		{
			openai = key;
		}
		else if (s.Provider == Provider.Gemini)
		{
			gemini = key;
		}
		if (openai.Length > 0 && (gemini.Length == 0 || s.Provider == Provider.OpenAI))
		{
			return new Ears("https://api.openai.com/v1", openai, "gpt-4o-mini-transcribe");
		}
		return (gemini.Length > 0) ? new Ears("", gemini, s.GeminiFinder) : null;
	}

	/// <param name="ask">Che cosa chiedere a Gemini; gli altri trascrivono e basta.</param>
	/// <param name="hint">Contesto per gli altri.</param>
	public async Task<string> HearAsync(HttpClient http, byte[] wav, string ask, string hint, CancellationToken ct)
	{
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, "");
		if (Address.Length > 0)
		{
			req.RequestUri = new Uri(Address + "/audio/transcriptions");
			if (Key.Length > 0)
			{
				req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Key);
			}
			ByteArrayContent file = new ByteArrayContent(wav);
			file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
			MultipartFormDataContent form = new MultipartFormDataContent
			{
				{ new StringContent(Model), "model" },
				{ file, "file", "voce.wav" }
			};
			// I modelli piccoli sul PC ripetono il contesto come se l'avesse detto la persona.
			if (hint.Length > 0 && Key.Length > 0)
			{
				form.Add(new StringContent(hint), "prompt");
			}
			req.Content = form;
		}
		else
		{
			req.RequestUri = new Uri("https://generativelanguage.googleapis.com/v1beta/models/" + Uri.EscapeDataString(Model) + ":generateContent");
			req.Headers.Add("x-goog-api-key", Key);
			req.Content = JsonContent.Create(new JsonObject
			{
				["contents"] = new JsonArray((JsonNode)new JsonObject
				{
					["role"] = "user",
					["parts"] = new JsonArray(new JsonNode[2]
					{
						new JsonObject { ["text"] = ask },
						new JsonObject { ["inlineData"] = new JsonObject
						{
							["mimeType"] = "audio/wav",
							["data"] = Convert.ToBase64String(wav)
						} }
					})
				}),
				["generationConfig"] = new JsonObject { ["thinkingConfig"] = new JsonObject { ["thinkingLevel"] = Brain.Level(Model, "minimal") } }
			});
		}
		using HttpResponseMessage res = await http.SendAsync(req, ct);
		res.EnsureSuccessStatusCode();
		JsonNode json = JsonNode.Parse(await res.Content.ReadAsStringAsync(ct));
		if (Address.Length > 0)
		{
			return json?["text"]?.ToString().Trim() ?? "";
		}
		return string.Concat(((json?["candidates"]?[0]?["content"]?["parts"] as JsonArray) ?? new JsonArray()).Where((JsonNode p) => p?["thought"]?.ToString() != "true").Select((JsonNode p) => p?["text"]?.ToString())).Trim();
	}
}
