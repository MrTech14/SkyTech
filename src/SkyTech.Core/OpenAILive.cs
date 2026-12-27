using System;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;

namespace SkyTech.Core;

public sealed class OpenAILive(Settings s, string key, Uri? endpoint = null) : LiveClient(endpoint ?? new Uri("wss://api.openai.com/v1/realtime?model=" + Uri.EscapeDataString(s.OpenAIModel)), key)
{
	public const string Coords = "x and y are pixels in the latest screen image you received; 0,0 is top left.";

	private readonly Lock _gate = new Lock();

	private readonly Queue<string> _images = new Queue<string>();

	private int _pending;

	private int _seq;

	private bool _active;

	private bool _owed;

	public override int MicRate => 24000;

	public override bool Streams => false;

	public override (int W, int H) Space(Frame f)
	{
		return (W: f.Width, H: f.Height);
	}

	protected override void Authorize(ClientWebSocketOptions o)
	{
		o.SetRequestHeader("Authorization", "Bearer " + Key);
	}

	protected override void Begin()
	{
		JsonArray jsonArray = Tools.Declarations("pixel in the latest screen image");
		foreach (JsonNode item in jsonArray)
		{
			item["type"] = "function";
		}
		JsonObject jsonObject = new JsonObject
		{
			["type"] = "audio/pcm",
			["rate"] = 24000
		};
		JsonObject jsonObject2 = new JsonObject
		{
			["type"] = "realtime",
			["instructions"] = Tools.Instructions(s, "x and y are pixels in the latest screen image you received; 0,0 is top left."),
			["output_modalities"] = new JsonArray((JsonNode?)(s.SpeakReplies ? "audio" : "text")),
			["audio"] = new JsonObject
			{
				["input"] = new JsonObject
				{
					["format"] = jsonObject,
					["transcription"] = new JsonObject
					{
						["model"] = "gpt-4o-mini-transcribe",
						["prompt"] = "Commands for a computer assistant, in any language." + ((s.Languages.Length > 0) ? (" Usually: " + s.Languages + ".") : "")
					},
					["turn_detection"] = new JsonObject
					{
						["type"] = "server_vad",
						["silence_duration_ms"] = (s.EndMs > 0) ? s.EndMs : s.PauseMs,
						["prefix_padding_ms"] = 200,
						["create_response"] = true,
						["interrupt_response"] = true
					}
				},
				["output"] = new JsonObject { ["format"] = jsonObject.DeepClone() }
			},
			["tools"] = jsonArray,
			["tool_choice"] = "auto"
		};
		if (s.OpenAIModel.StartsWith("gpt-realtime-2", StringComparison.Ordinal) && !s.OpenAIModel.StartsWith("gpt-realtime-2025", StringComparison.Ordinal))
		{
			jsonObject2["reasoning"] = new JsonObject { ["effort"] = ((s.Thinking == Thinking.Veloce) ? "minimal" : "low") };
		}
		Post(new JsonObject
		{
			["type"] = "session.update",
			["session"] = jsonObject2
		});
	}

	public override void SendAudio(ReadOnlySpan<byte> pcm)
	{
		Post(new JsonObject
		{
			["type"] = "input_audio_buffer.append",
			["audio"] = Convert.ToBase64String(pcm)
		});
	}

	public override void SendFrame(Frame f)
	{
		using (_gate.EnterScope())
		{
			string text = $"img_{++_seq}";
			Item(new JsonObject
			{
				["id"] = text,
				["type"] = "message",
				["role"] = "user",
				["content"] = new JsonArray((JsonNode)new JsonObject
				{
					["type"] = "input_image",
					["detail"] = "high",
					["image_url"] = "data:image/jpeg;base64," + Convert.ToBase64String(f.Jpeg)
				})
			});
			_images.Enqueue(text);
			while (_images.Count > 2)
			{
				Post(new JsonObject
				{
					["type"] = "conversation.item.delete",
					["item_id"] = _images.Dequeue()
				});
			}
		}
	}

	public override void SendText(string text)
	{
		Item(new JsonObject
		{
			["type"] = "message",
			["role"] = "user",
			["content"] = new JsonArray((JsonNode)new JsonObject
			{
				["type"] = "input_text",
				["text"] = text
			})
		});
		using (_gate.EnterScope())
		{
			_owed = true;
			Respond();
		}
	}

	public override void SendResult(ToolCall call, JsonObject result, Frame? view)
	{
		Item(new JsonObject
		{
			["type"] = "function_call_output",
			["call_id"] = call.Id,
			["output"] = result.ToJsonString()
		});
		if ((object)view != null)
		{
			SendFrame(view);
		}
		using (_gate.EnterScope())
		{
			_pending = Math.Max(0, _pending - 1);
			_owed = true;
			Respond();
		}
	}

	private void Item(JsonObject item)
	{
		Post(new JsonObject
		{
			["type"] = "conversation.item.create",
			["item"] = item
		});
	}

	private void Respond()
	{
		if (_owed && !_active && _pending <= 0)
		{
			_owed = false;
			_active = true;
			Post(new JsonObject { ["type"] = "response.create" });
		}
	}

	protected override void Handle(JsonObject m)
	{
		string text = m["type"]?.ToString();
		if (text == null)
		{
			return;
		}
		switch (text.Length)
		{
		case 15:
			if (text == "session.updated")
			{
				OnReady();
			}
			break;
		case 33:
			if (text == "input_audio_buffer.speech_started")
			{
				OnSpeech();
				OnInterrupted();
			}
			break;
		case 53:
			if (text == "conversation.item.input_audio_transcription.completed")
			{
				OnUserText(m["transcript"]?.ToString() ?? "");
			}
			break;
		case 16:
			if (!(text == "response.created"))
			{
				break;
			}
			using (_gate.EnterScope())
			{
				_active = true;
				break;
			}
		case 27:
			if (text == "response.output_audio.delta")
			{
				OnReplyAudio(Convert.FromBase64String(m["delta"].ToString()));
			}
			break;
		case 38:
			if (!(text == "response.output_audio_transcript.delta"))
			{
				break;
			}
			goto IL_019a;
		case 26:
			if (!(text == "response.output_text.delta"))
			{
				break;
			}
			goto IL_019a;
		case 25:
		{
			if (!(text == "response.output_item.done") || !(m["item"]?["type"]?.ToString() == "function_call"))
			{
				break;
			}
			JsonNode jsonNode = m["item"];
			if (!(jsonNode["status"]?.ToString() == "incomplete"))
			{
				using (_gate.EnterScope())
				{
					_pending++;
				}
				JsonObject args;
				try
				{
					args = (JsonNode.Parse(jsonNode["arguments"]?.ToString() ?? "{}") as JsonObject) ?? new JsonObject();
				}
				catch (JsonException)
				{
					args = new JsonObject();
				}
				OnCall(new ToolCall(jsonNode["call_id"].ToString(), jsonNode["name"].ToString(), args));
			}
			break;
		}
		case 13:
			if (text == "response.done")
			{
				using (_gate.EnterScope())
				{
					_active = false;
					Respond();
				}
				if (m["response"]?["status"]?.ToString() == "failed")
				{
					OnClosed(m["response"]?["status_details"]?["error"]?["message"]?.ToString() ?? "risposta non riuscita");
				}
				else
				{
					OnTurnDone();
				}
			}
			break;
		case 5:
			{
				if (!(text == "error"))
				{
					break;
				}
				bool flag;
				switch (m["error"]?["code"]?.ToString() ?? "")
				{
				case "conversation_already_has_active_response":
					using (_gate.EnterScope())
					{
						_active = true;
						_owed = true;
						return;
					}
				case "response_cancel_not_active":
				case "item_delete_invalid_item_id":
				case "input_audio_buffer_commit_empty":
					flag = true;
					break;
				default:
					flag = false;
					break;
				}
				if (!flag)
				{
					OnClosed(m["error"]?["message"]?.ToString() ?? "errore");
				}
				break;
			}
			IL_019a:
			OnReplyText(m["delta"]?.ToString() ?? "");
			break;
		}
	}
}
