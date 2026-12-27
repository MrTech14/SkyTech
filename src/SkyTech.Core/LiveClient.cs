using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace SkyTech.Core;

public abstract class LiveClient(Uri uri, string key) : IAsyncDisposable
{
	private readonly Channel<string> _out = Channel.CreateUnbounded<string>(new UnboundedChannelOptions
	{
		SingleReader = true
	});

	private readonly CancellationTokenSource _cts = new CancellationTokenSource();

	private ClientWebSocket? _ws;

	private Task _loops = Task.CompletedTask;

	protected string Key => key;

	public abstract int MicRate { get; }

	public abstract bool Streams { get; }

	public event Action? Ready;

	public event Action<ToolCall>? Called;

	public event Action<IReadOnlyList<string>>? CallsCancelled;

	public event Action<string>? UserText;

	public event Action<string>? ReplyText;

	public event Action<byte[]>? ReplyAudio;

	public event Action? Interrupted;

	public event Action? SpeechStarted;

	/// <summary>Finita una frase, ma il modello sta ancora lavorando alla richiesta.</summary>
	public event Action? PartDone;

	public event Action? TurnDone;

	public event Action? Expiring;

	public event Action<string>? Closed;

	public abstract (int W, int H) Space(Frame f);

	protected abstract void Authorize(ClientWebSocketOptions o);

	protected abstract void Begin();

	protected abstract void Handle(JsonObject m);

	public abstract void SendAudio(ReadOnlySpan<byte> pcm);

	/// <summary>La persona ha finito la frase: il servizio può rispondere senza aspettare altro silenzio.</summary>
	public virtual void SpeechEnded()
	{
	}

	public abstract void SendFrame(Frame f);

	public abstract void SendText(string text);

	public abstract void SendResult(ToolCall call, JsonObject result, Frame? view);

	public virtual void MicPaused()
	{
	}

	public virtual async Task ConnectAsync(CancellationToken ct)
	{
		_ws = new ClientWebSocket();
		_ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(15L);
		Authorize(_ws.Options);
		using CancellationTokenSource link = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts.Token);
		link.CancelAfter(TimeSpan.FromSeconds(12L));
		await _ws.ConnectAsync(uri, link.Token);
		LiveClient liveClient = this;
		Task[] buffer = new Task[2];
		buffer[0] = Task.Run((Func<Task?>)SendLoop);
		buffer[1] = Task.Run((Func<Task?>)ReceiveLoop);
		liveClient._loops = Task.WhenAll(buffer);
		Begin();
	}

	protected void Post(JsonNode n)
	{
		_out.Writer.TryWrite(n.ToJsonString());
	}

	private async Task SendLoop()
	{
		_ = 2;
		try
		{
			await foreach (string item in _out.Reader.ReadAllAsync(_cts.Token))
			{
				await _ws.SendAsync(Encoding.UTF8.GetBytes(item), WebSocketMessageType.Text, endOfMessage: true, _cts.Token);
			}
		}
		catch (Exception)
		{
		}
	}

	private async Task ReceiveLoop()
	{
		byte[] buf = new byte[65536];
		using MemoryStream ms = new MemoryStream();
		string why = "";
		try
		{
			while (!_cts.IsCancellationRequested)
			{
				WebSocketReceiveResult webSocketReceiveResult = await _ws.ReceiveAsync(buf, _cts.Token);
				if (webSocketReceiveResult.MessageType == WebSocketMessageType.Close)
				{
					why = _ws.CloseStatusDescription ?? "";
					break;
				}
				ms.Write(buf, 0, webSocketReceiveResult.Count);
				if (!webSocketReceiveResult.EndOfMessage)
				{
					continue;
				}
				string json = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
				ms.SetLength(0L);
				try
				{
					if (JsonNode.Parse(json) is JsonObject m)
					{
						Handle(m);
					}
				}
				catch (JsonException)
				{
				}
			}
		}
		catch (OperationCanceledException)
		{
			return;
		}
		catch (Exception ex3)
		{
			why = ex3.Message;
		}
		if (!_cts.IsCancellationRequested)
		{
			Closed?.Invoke(why);
		}
	}

	protected void OnReady()
	{
		Ready?.Invoke();
	}

	protected void OnCall(ToolCall c)
	{
		Called?.Invoke(c);
	}

	protected void OnCancelled(IReadOnlyList<string> ids)
	{
		CallsCancelled?.Invoke(ids);
	}

	protected void OnUserText(string s)
	{
		UserText?.Invoke(s);
	}

	protected void OnReplyText(string s)
	{
		ReplyText?.Invoke(s);
	}

	protected void OnReplyAudio(byte[] b)
	{
		ReplyAudio?.Invoke(b);
	}

	protected void OnInterrupted()
	{
		Interrupted?.Invoke();
	}

	protected void OnSpeech()
	{
		SpeechStarted?.Invoke();
	}

	protected void OnPartDone()
	{
		PartDone?.Invoke();
	}

	protected void OnTurnDone()
	{
		TurnDone?.Invoke();
	}

	protected void OnExpiring()
	{
		Expiring?.Invoke();
	}

	protected void OnClosed(string why)
	{
		Closed?.Invoke(why);
	}

	public virtual async ValueTask DisposeAsync()
	{
		_cts.Cancel();
		_out.Writer.TryComplete();
		try
		{
			_ws?.Abort();
		}
		catch
		{
		}
		try
		{
			await _loops.WaitAsync(TimeSpan.FromSeconds(2L));
		}
		catch
		{
		}
		_ws?.Dispose();
		GC.SuppressFinalize(this);
	}
}
