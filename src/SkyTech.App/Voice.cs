using System;
using NAudio.Wave;

namespace SkyTech.App;

public sealed class Voice : IDisposable
{
	private readonly BufferedWaveProvider _buf = new BufferedWaveProvider(new WaveFormat(24000, 16, 1))
	{
		BufferDuration = TimeSpan.FromSeconds(60L),
		DiscardOnBufferOverflow = true
	};

	private readonly WaveOutEvent _out = new WaveOutEvent
	{
		DesiredLatency = 120
	};

	private long _quietAt;

	public bool Speaking
	{
		get
		{
			if (_buf.BufferedBytes <= 0)
			{
				return Environment.TickCount64 < _quietAt;
			}
			return true;
		}
	}

	public Voice()
	{
		_out.Init(_buf);
		_out.Play();
	}

	public void Play(byte[] b)
	{
		_buf.AddSamples(b, 0, b.Length);
		_quietAt = Environment.TickCount64 + (long)_buf.BufferedDuration.TotalMilliseconds + 250;
	}

	public void Hush()
	{
		_buf.ClearBuffer();
		_quietAt = Environment.TickCount64 + 150;
	}

	public void Dispose()
	{
		try
		{
			_out.Dispose();
		}
		catch
		{
		}
	}
}
