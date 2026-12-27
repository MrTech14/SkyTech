using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.WebSockets;
using System.Text.Json.Nodes;

namespace SkyTech.Core;

public sealed class GeminiLive(Settings s, string key, string? resume, Uri? endpoint = null) : LiveClient(endpoint ?? Default, key)
{
	private static readonly Uri Default = new Uri("wss://generativelanguage.googleapis.com/ws/google.ai.generativelanguage.v1beta.GenerativeService.BidiGenerateContent");

	public const string Coords = "x and y go from 0 to 1000 across the whole screen: 0,0 is top left and 1000,1000 is bottom right.";

	public string? ResumeHandle { get; private set; } = resume;

	public override int MicRate => 16000;

	public override bool Streams => true;

	public override (int W, int H) Space(Frame f)
	{
		return (W: 1000, H: 1000);
	}

	protected override void Authorize(ClientWebSocketOptions o)
	{
		o.SetRequestHeader("x-goog-api-key", Key);
	}

	protected override void Begin()
	{
		JsonObject jsonObject = new JsonObject();
		string resumeHandle = ResumeHandle;
		if (resumeHandle != null && resumeHandle.Length > 0)
		{
			jsonObject["handle"] = ResumeHandle;
		}
		JsonObject generation = new JsonObject
		{
			["responseModalities"] = new JsonArray((JsonNode?)"AUDIO"),
			["mediaResolution"] = "MEDIA_RESOLUTION_HIGH"
		};
		JsonArray tools = Upper(Tools.Declarations("0 to 1000"));
		if (s.Reasons)
		{
			// Senza questo campo gemini-live-1 usa il livello minimo e non ragiona.
			generation["thinkingConfig"] = new JsonObject { ["thinkingLevel"] = "LOW" };
			foreach (JsonNode tool in tools)
			{
				tool["behavior"] = "NON_BLOCKING";
			}
		}
		Post(new JsonObject { ["setup"] = new JsonObject
		{
			["model"] = "models/" + s.GeminiModel,
			["generationConfig"] = generation,
			["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray((JsonNode)new JsonObject { ["text"] = Tools.Instructions(s, "x and y go from 0 to 1000 across the whole screen: 0,0 is top left and 1000,1000 is bottom right.") }) },
			["tools"] = new JsonArray((JsonNode)new JsonObject { ["functionDeclarations"] = tools }),
			["realtimeInputConfig"] = new JsonObject { ["automaticActivityDetection"] = new JsonObject
			{
				// Di solito la fine della frase la segnala SkyTech, prima; questo vale quando c'è rumore.
				["silenceDurationMs"] = s.PauseMs,
				["prefixPaddingMs"] = 200
			} },
			["inputAudioTranscription"] = new JsonObject(),
			["outputAudioTranscription"] = new JsonObject(),
			["contextWindowCompression"] = new JsonObject { ["slidingWindow"] = new JsonObject() },
			["sessionResumption"] = jsonObject
		} });
	}

	private static JsonArray Upper(JsonArray a)
	{
		Walk(a);
		return a;
		static void Walk(JsonNode? n)
		{
			if (n is JsonObject jsonObject)
			{
				if (jsonObject["type"] is JsonValue jsonValue && jsonValue.TryGetValue<string>(out string value))
				{
					jsonObject["type"] = value.ToUpperInvariant();
				}
				if (jsonObject["parameters"] is JsonObject jsonObject2 && jsonObject2["properties"] is JsonObject { Count: 0 })
				{
					jsonObject.Remove("parameters");
				}
				{
					foreach (KeyValuePair<string, JsonNode> item in jsonObject.ToList())
					{
						Walk(item.Value);
					}
					return;
				}
			}
			if (n is JsonArray jsonArray)
			{
				foreach (JsonNode item2 in jsonArray)
				{
					Walk(item2);
				}
			}
		}
	}

	private void Realtime(string kind, JsonNode value)
	{
		Post(new JsonObject { ["realtimeInput"] = new JsonObject { [kind] = value } });
	}

	public override void SendAudio(ReadOnlySpan<byte> pcm)
	{
		Realtime("audio", new JsonObject
		{
			["data"] = Convert.ToBase64String(pcm),
			["mimeType"] = "audio/pcm;rate=16000"
		});
	}

	public override void SendFrame(Frame f)
	{
		Realtime("video", new JsonObject
		{
			["data"] = Convert.ToBase64String(f.Jpeg),
			["mimeType"] = "image/jpeg"
		});
	}

	public override void SendText(string text)
	{
		Realtime("text", text);
	}

	public override void SpeechEnded()
	{
		Realtime("audioStreamEnd", true);
	}

	public override void MicPaused()
	{
		Realtime("audioStreamEnd", true);
	}

	public override void SendResult(ToolCall call, JsonObject result, Frame? view)
	{
		if ((object)view != null)
		{
			SendFrame(view);
		}
		Post(new JsonObject { ["toolResponse"] = new JsonObject { ["functionResponses"] = new JsonArray((JsonNode)new JsonObject
		{
			["id"] = call.Id,
			["name"] = call.Name,
			["response"] = result
		}) } });
	}

	protected override void Handle(JsonObject m)
	{
		if (m["setupComplete"] != null)
		{
			OnReady();
		}
		if (m["sessionResumptionUpdate"] is JsonObject jsonObject)
		{
			JsonNode? jsonNode = jsonObject["resumable"];
			if (jsonNode != null && jsonNode.GetValue<bool>())
			{
				string text = jsonObject["newHandle"]?.ToString();
				if (text != null && text.Length > 0)
				{
					ResumeHandle = text;
				}
			}
		}
		if (m["goAway"] != null)
		{
			OnExpiring();
		}
		if (m["toolCallCancellation"]?["ids"] is JsonArray source)
		{
			OnCancelled(source.Select((JsonNode i) => i.ToString()).ToList());
		}
		if (m["serverContent"] is JsonObject jsonObject2)
		{
			JsonNode? jsonNode2 = jsonObject2["interrupted"];
			if (jsonNode2 != null && jsonNode2.GetValue<bool>())
			{
				OnInterrupted();
			}
			string text2 = jsonObject2["inputTranscription"]?["text"]?.ToString();
			if (text2 != null && text2.Length > 0)
			{
				OnUserText(text2);
			}
			string text3 = jsonObject2["outputTranscription"]?["text"]?.ToString();
			if (text3 != null && text3.Length > 0)
			{
				OnReplyText(text3);
			}
			if (jsonObject2["modelTurn"]?["parts"] is JsonArray jsonArray)
			{
				foreach (JsonNode item in jsonArray)
				{
					string text4 = item?["inlineData"]?["data"]?.ToString();
					if (text4 != null && text4.Length > 0)
					{
						OnReplyAudio(Convert.FromBase64String(text4));
					}
				}
			}
			JsonNode? jsonNode3 = jsonObject2["turnComplete"];
			if (jsonNode3 != null && jsonNode3.GetValue<bool>())
			{
				if (jsonObject2["interactionStatus"]?.ToString() == "IN_PROGRESS")
				{
					OnPartDone();
				}
				else
				{
					OnTurnDone();
				}
			}
		}
		if (!(m["toolCall"]?["functionCalls"] is JsonArray jsonArray2))
		{
			return;
		}
		foreach (JsonNode item2 in jsonArray2)
		{
			OnCall(new ToolCall(item2["id"]?.ToString() ?? "", item2["name"]?.ToString() ?? "", (item2["args"] as JsonObject) ?? new JsonObject()));
		}
	}
}
