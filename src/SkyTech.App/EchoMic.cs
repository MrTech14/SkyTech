using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.Wave;

namespace SkyTech.App;

/// <summary>
/// Microfono con la cancellazione dell'eco di Windows (Voice Capture DSP): toglie ciò che esce dalle casse.
/// Senza, le parole di un video sembrano comandi della persona.
/// </summary>
internal sealed class EchoMic : IDisposable
{
	public const int Rate = 16000;

	private const int ChunkBytes = Rate / 25 * 2;

	private const int Incomplete = 0x01000000;

	private volatile bool _stop;

	/// <param name="failed">Chiamata una volta sola se non funziona o resta muto: allora si usa il microfono normale.</param>
	public EchoMic(Action<byte[]> data, Action<string> failed)
	{
		new Thread(() =>
		{
			try
			{
				Run(data);
			}
			catch (Exception ex)
			{
				if (!_stop)
				{
					failed(ex.Message);
				}
			}
		})
		{
			IsBackground = true,
			Priority = ThreadPriority.AboveNormal,
			Name = "microfono"
		}.Start();
	}

	public void Dispose()
	{
		_stop = true;
	}

	private void Run(Action<byte[]> data)
	{
		// Il componente funziona solo se dalle casse esce qualcosa, anche silenzio: dopo una sospensione del PC non è detto.
		using WaveOutEvent quiet = new WaveOutEvent();
		quiet.Init(new SilenceProvider(new WaveFormat(48000, 16, 2)));
		quiet.Play();
		object dsp = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("745057c7-f353-4f2d-a7ee-58434477730e"), throwOnError: true));
		using MediaBuffer buffer = new MediaBuffer(Rate * 2);
		nint unknown = Marshal.GetComInterfaceForObject(buffer, typeof(IMediaBuffer));
		nint format = Marshal.AllocCoTaskMem(18);
		IMediaObject media = (IMediaObject)dsp;
		try
		{
			PropertyKey mode = new PropertyKey
			{
				Format = new Guid("6f52c567-0360-4bd2-9617-ccbf1421c939"),
				Id = 2
			};
			// 0 = una voce sola con cancellazione dell'eco; da solo il componente prende microfono e casse predefiniti.
			PropVariant echo = new PropVariant { Type = 3 };
			((IPropertyStore)dsp).SetValue(ref mode, ref echo);
			Marshal.Copy(new short[] { 1, 1, Rate, 0, Rate * 2, 0, 2, 16, 0 }, 0, format, 9);
			MediaType type = new MediaType
			{
				Major = new Guid("73647561-0000-0010-8000-00aa00389b71"),
				Sub = new Guid("00000001-0000-0010-8000-00aa00389b71"),
				FixedSize = 1,
				Kind = new Guid("05589f81-c356-11ce-bf01-00aa0055595a"),
				FormatBytes = 18,
				Format = format
			};
			media.SetOutputType(0, ref type, 0);
			media.AllocateStreamingResources();
			List<byte> ready = new List<byte>();
			bool heard = false;
			long start = Environment.TickCount64;
			while (!_stop)
			{
				Thread.Sleep(15);
				OutputBuffer output;
				do
				{
					buffer.Length = 0;
					output = new OutputBuffer { Buffer = unknown };
					Marshal.ThrowExceptionForHR(media.ProcessOutput(0, 1, ref output, out _));
					ready.AddRange(buffer.Read());
				}
				while ((output.Status & Incomplete) != 0 && !_stop);
				while (ready.Count >= ChunkBytes && !_stop)
				{
					byte[] chunk = ready.GetRange(0, ChunkBytes).ToArray();
					ready.RemoveRange(0, ChunkBytes);
					heard |= chunk.AsSpan().ContainsAnyExcept((byte)0);
					data(chunk);
				}
				if (!heard && Environment.TickCount64 - start > 2500)
				{
					throw new InvalidOperationException("nessun suono");
				}
			}
			media.FreeStreamingResources();
		}
		finally
		{
			Marshal.Release(unknown);
			Marshal.FreeCoTaskMem(format);
			Marshal.FinalReleaseComObject(dsp);
		}
	}

	private sealed class MediaBuffer(int size) : IMediaBuffer, IDisposable
	{
		private readonly nint _memory = Marshal.AllocCoTaskMem(size);

		public int Length;

		public int SetLength(int length)
		{
			Length = length;
			return 0;
		}

		public int GetMaxLength(out int length)
		{
			length = size;
			return 0;
		}

		public int GetBufferAndLength(nint memory, nint length)
		{
			if (memory != 0)
			{
				Marshal.WriteIntPtr(memory, _memory);
			}
			if (length != 0)
			{
				Marshal.WriteInt32(length, Length);
			}
			return 0;
		}

		public byte[] Read()
		{
			byte[] bytes = new byte[Length];
			Marshal.Copy(_memory, bytes, 0, Length);
			return bytes;
		}

		public void Dispose()
		{
			Marshal.FreeCoTaskMem(_memory);
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct MediaType
	{
		public Guid Major;

		public Guid Sub;

		public int FixedSize;

		public int Compressed;

		public int SampleSize;

		public Guid Kind;

		public nint Unknown;

		public int FormatBytes;

		public nint Format;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct OutputBuffer
	{
		public nint Buffer;

		public int Status;

		public long Time;

		public long Length;
	}

	[StructLayout(LayoutKind.Sequential, Pack = 4)]
	private struct PropertyKey
	{
		public Guid Format;

		public int Id;
	}

	[StructLayout(LayoutKind.Explicit, Size = 24)]
	private struct PropVariant
	{
		[FieldOffset(0)]
		public short Type;

		[FieldOffset(8)]
		public int Value;
	}

	[ComImport]
	[Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IPropertyStore
	{
		void GetCount(out int count);

		void GetAt(int index, out PropertyKey key);

		void GetValue(ref PropertyKey key, out PropVariant value);

		void SetValue(ref PropertyKey key, ref PropVariant value);

		void Commit();
	}

	/// <summary>L'ordine dei metodi è quello di Windows e non si può cambiare, anche se qui ne servono solo quattro.</summary>
	[ComImport]
	[Guid("d8ad0f58-5494-4102-97c5-ec798e59bcf4")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IMediaObject
	{
		void GetStreamCount(out int inputs, out int outputs);

		void GetInputStreamInfo(int stream, out int flags);

		void GetOutputStreamInfo(int stream, out int flags);

		void GetInputType(int stream, int index, nint type);

		void GetOutputType(int stream, int index, nint type);

		void SetInputType(int stream, nint type, int flags);

		void SetOutputType(int stream, ref MediaType type, int flags);

		void GetInputCurrentType(int stream, nint type);

		void GetOutputCurrentType(int stream, nint type);

		void GetInputSizeInfo(int stream, out int size, out int ahead, out int align);

		void GetOutputSizeInfo(int stream, out int size, out int align);

		void GetInputMaxLatency(int stream, out long latency);

		void SetInputMaxLatency(int stream, long latency);

		void Flush();

		void Discontinuity(int stream);

		void AllocateStreamingResources();

		void FreeStreamingResources();

		void GetInputStatus(int stream, out int flags);

		void ProcessInput(int stream, nint buffer, int flags, long time, long length);

		[PreserveSig]
		int ProcessOutput(int flags, int count, ref OutputBuffer output, out int status);

		void Lock(int on);
	}
}

/// <summary>Pubblica perché Windows deve poterla chiamare.</summary>
[ComVisible(true)]
[Guid("59eff8b9-938c-4a26-82f2-95cb84cdc837")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IMediaBuffer
{
	[PreserveSig]
	int SetLength(int length);

	[PreserveSig]
	int GetMaxLength(out int length);

	[PreserveSig]
	int GetBufferAndLength(nint memory, nint length);
}
