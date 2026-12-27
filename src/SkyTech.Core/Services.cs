using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SkyTech.Core;

/// <summary>Un'intelligenza artificiale. Claude ha un formato suo, gli altri parlano tutti quello di OpenAI.</summary>
/// <param name="Home">Gira su questo PC: è piccola, quindi riceve istruzioni brevi e uno schermo per volta.</param>
public sealed record Service(string Name, string Address, bool Claude = false, bool Home = false)
{
	public void Authorize(HttpRequestMessage req, string key)
	{
		if (Claude)
		{
			req.Headers.Add("x-api-key", key);
			req.Headers.Add("anthropic-version", "2023-06-01");
		}
		else if (key.Length > 0)
		{
			req.Headers.Add("Authorization", "Bearer " + key);
		}
	}
}

public static class Services
{
	public static readonly Service Claude = new Service("Claude", "https://api.anthropic.com/v1", Claude: true);

	/// <summary>Servizi la cui chiave si riconosce da come inizia.</summary>
	private static readonly (string Start, Service Service)[] Marked =
	{
		("sk-or-", new Service("OpenRouter", "https://openrouter.ai/api/v1")),
		("gsk_", new Service("Groq", "https://api.groq.com/openai/v1")),
		("xai-", new Service("xAI Grok", "https://api.x.ai/v1")),
		("csk-", new Service("Cerebras", "https://api.cerebras.ai/v1")),
		("nvapi-", new Service("NVIDIA", "https://integrate.api.nvidia.com/v1")),
		("hf_", new Service("Hugging Face", "https://router.huggingface.co/v1")),
		("fw_", new Service("Fireworks", "https://api.fireworks.ai/inference/v1")),
		("tgp_v1_", new Service("Together", "https://api.together.xyz/v1"))
	};

	/// <summary>Servizi la cui chiave non dice di chi è: li sceglie la persona. Provarla a caso la darebbe ad altre aziende.</summary>
	public static readonly Service[] Unmarked =
	{
		new Service("Mistral", "https://api.mistral.ai/v1"),
		new Service("DeepSeek", "https://api.deepseek.com/v1"),
		new Service("Qwen", "https://dashscope-intl.aliyuncs.com/compatible-mode/v1"),
		new Service("Kimi", "https://api.moonshot.ai/v1"),
		new Service("Ollama", "http://localhost:11434/v1")
	};

	/// <summary>Di chi è la chiave, se si capisce da come inizia.</summary>
	public static (Provider Provider, Service? Service)? Find(string key)
	{
		if (key.StartsWith("sk-ant-", StringComparison.Ordinal))
		{
			return (Provider.Claude, Claude);
		}
		if (key.StartsWith("AIza", StringComparison.Ordinal) || key.StartsWith("AQ.", StringComparison.Ordinal))
		{
			return (Provider.Gemini, null);
		}
		if (Regex.IsMatch(key, "^sk-(proj|svcacct|admin)-|^sk-.*T3BlbkFJ"))
		{
			return (Provider.OpenAI, null);
		}
		Service? service = Marked.FirstOrDefault(((string Start, Service Service) m) => key.StartsWith(m.Start, StringComparison.Ordinal)).Service;
		return (service == null) ? null : (Provider.Other, service);
	}

	/// <summary>Controlla la chiave e, se serve, sceglie il modello fra quelli che il servizio offre.</summary>
	public static async Task<string> ModelAsync(HttpClient http, Service service, string key, string model, CancellationToken ct)
	{
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, service.Address + "/models" + (service.Claude ? "?limit=1000" : ""));
		service.Authorize(req, key);
		using HttpResponseMessage res = await http.SendAsync(req, ct);
		if (!res.IsSuccessStatusCode)
		{
			// Non tutti hanno l'elenco: se il modello è già scelto si va avanti lo stesso.
			if (model.Length > 0 && res.StatusCode is not (System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden))
			{
				return model;
			}
			throw new HttpRequestException((int)res.StatusCode + " " + Reason(await res.Content.ReadAsStringAsync(ct)));
		}
		if (model.Length > 0)
		{
			return model;
		}
		JsonArray list = (JsonNode.Parse(await res.Content.ReadAsStringAsync(ct))?["data"] as JsonArray) ?? new JsonArray();
		return Pick(list) ?? throw new HttpRequestException("404 model not found");
	}

	/// <summary>Il più recente fra i modelli che vedono le immagini; se nessuno lo dichiara, il più recente che scrive.</summary>
	public static string? Pick(JsonArray models)
	{
		return (from m in models
			let id = m?["id"]?.ToString() ?? ""
			where id.Length > 0 && !Regex.IsMatch(id, "embed|whisper|tts|speech|audio|image|imagine|video|moderation|guard|safeguard|rerank|ocr|transcri|realtime|orpheus|playai", RegexOptions.IgnoreCase)
			let inputs = (m["architecture"]?["input_modalities"] ?? m["input_modalities"])?.ToJsonString() ?? ""
			let sees = inputs.Contains("image") || m["capabilities"]?["vision"]?.ToString() == "true" || Regex.IsMatch(id, "vision|-vl|pixtral|maverick|scout|grok-[3-9]|kimi-k[2-9]|mistral-(medium|large)", RegexOptions.IgnoreCase)
			let tools = m["supported_parameters"] is not JsonArray p || p.Any((JsonNode x) => x?.ToString() == "tools")
			orderby tools descending, sees descending, long.TryParse(m["created"]?.ToString(), out long at) ? at : 0L descending
			select id).FirstOrDefault();
	}

	/// <summary>Il motivo scritto nella risposta del servizio.</summary>
	public static string Reason(string body)
	{
		try
		{
			// Alcuni mettono un oggetto in "error", altri solo il testo.
			JsonObject? o = JsonNode.Parse(body) as JsonObject;
			return ((o?["error"] as JsonObject)?["message"] ?? o?["message"] ?? o?["error"])?.ToString() ?? "";
		}
		catch (System.Text.Json.JsonException)
		{
			return "";
		}
	}
}
