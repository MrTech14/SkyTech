using System;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.Wave;

namespace SkyTech.App;

public sealed class Mic : IDisposable
{
	private readonly int _rate;

	private readonly object _gate = new object();

	private EchoMic? _echo;

	private WaveInEvent? _plain;

	private bool _closed;

	private int _failed;

	private short _edge;

	public Func<bool>? Gate;

	public event Action<byte[]>? Data;

	public event Action<double>? Level;

	public Mic(int rate)
	{
		_rate = rate;
		if (WaveInEvent.DeviceCount == 0)
		{
			throw new InvalidOperationException("nessun microfono");
		}
		Clean();
	}

	/// <summary>Se l'eco non si può togliere riprova due volte, poi passa al microfono normale.</summary>
	private void Clean()
	{
		lock (_gate)
		{
			if (_closed)
			{
				return;
			}
			_echo = new EchoMic((byte[] b) => Heard((_rate == EchoMic.Rate) ? b : Stretch(b)), (string why) =>
			{
				Store.Log("cancellazione dell'eco: " + why);
				if (++_failed < 3)
				{
					Thread.Sleep(700);
					Clean();
					return;
				}
				Store.Log("uso il microfono normale");
				Plain();
			});
		}
	}

	private void Plain()
	{
		lock (_gate)
		{
			if (_closed)
			{
				return;
			}
			try
			{
				_plain = new WaveInEvent
				{
					WaveFormat = new WaveFormat(_rate, 16, 1),
					BufferMilliseconds = 40,
					NumberOfBuffers = 3
				};
				_plain.DataAvailable += (object? _, WaveInEventArgs e) => Heard(e.Buffer.AsSpan(0, e.BytesRecorded).ToArray());
				_plain.StartRecording();
			}
			catch (Exception ex)
			{
				Store.Log("microfono: " + ex.Message);
			}
		}
	}

	private void Heard(byte[] sound)
	{
		if (Gate?.Invoke() ?? false)
		{
			Array.Clear(sound);
		}
		double sum = 0.0;
		ReadOnlySpan<short> samples = MemoryMarshal.Cast<byte, short>(sound);
		foreach (short v in samples)
		{
			sum += (double)v * (double)v;
		}
		Level?.Invoke(Math.Min(1.0, Math.Sqrt(sum / (double)Math.Max(1, samples.Length)) / 6000.0));
		Data?.Invoke(sound);
	}

	/// <summary>Da 16 a 24 kHz, per OpenAI: ogni due campioni ne servono tre.</summary>
	private byte[] Stretch(byte[] sound)
	{
		ReadOnlySpan<short> from = MemoryMarshal.Cast<byte, short>(sound);
		byte[] bytes = new byte[sound.Length * _rate / EchoMic.Rate];
		Span<short> to = MemoryMarshal.Cast<byte, short>(bytes.AsSpan());
		for (int i = 0; i < to.Length; i++)
		{
			double at = (double)i * (double)from.Length / (double)to.Length;
			int n = (int)at;
			short before = (n == 0) ? _edge : from[n - 1];
			to[i] = (short)((double)before + (double)(from[n] - before) * (at - (double)n));
		}
		_edge = from[from.Length - 1];
		return bytes;
	}

	public void Dispose()
	{
		lock (_gate)
		{
			_closed = true;
			_echo?.Dispose();
			try
			{
				_plain?.StopRecording();
				_plain?.Dispose();
			}
			catch
			{
			}
		}
	}
}
