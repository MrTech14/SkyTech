using System;
using System.Globalization;
using System.Runtime.InteropServices;

namespace SkyTech.App;

/// <summary>Volume del PC, letto e scritto direttamente da Windows.</summary>
internal static class Loudness
{
	private const float Step = 0.1f;

	/// <param name="to">up, down, mute, unmute o un numero da 0 a 100.</param>
	/// <returns>Il livello di adesso, o vuoto se non riesce.</returns>
	public static string Set(string to)
	{
		object? list = null;
		object? sound = null;
		try
		{
			list = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("bcde0395-e52f-467c-8e3d-c4579291692e"), throwOnError: true));
			((IDevices)list).GetDefaultAudioEndpoint(0, 1, out IDevice device);
			Guid id = typeof(IVolume).GUID;
			device.Activate(ref id, 23, 0, out sound);
			IVolume volume = (IVolume)sound;
			volume.GetMasterVolumeLevelScalar(out float now);
			Guid none = Guid.Empty;
			float? next = to switch
			{
				"up" => now + Step,
				"down" => now - Step,
				"mute" or "unmute" => null,
				_ => int.Parse(to, NumberStyles.None, CultureInfo.InvariantCulture) / 100f
			};
			if (next is float level)
			{
				now = Math.Clamp(level, 0f, 1f);
				volume.SetMasterVolumeLevelScalar(now, ref none);
			}
			volume.SetMute((to == "mute") ? 1 : 0, ref none);
			string said = (to == "mute") ? "0%" : ((int)Math.Round(now * 100f) + "%");
			Store.Log("volume " + to + ": " + said);
			return said;
		}
		catch (Exception ex)
		{
			Store.Log("volume: " + ex.GetType().Name);
			return "";
		}
		finally
		{
			foreach (object? used in new[] { sound, list })
			{
				if (used != null)
				{
					Marshal.ReleaseComObject(used);
				}
			}
		}
	}

	[ComImport]
	[Guid("a95664d2-9614-4f35-a746-de8db63617e6")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IDevices
	{
		void EnumAudioEndpoints(int flow, int mask, out nint devices);

		void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
	}

	[ComImport]
	[Guid("d666063f-1587-4e43-81f1-b948e807363f")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IDevice
	{
		void Activate(ref Guid id, int context, nint options, [MarshalAs(UnmanagedType.IUnknown)] out object made);
	}

	/// <summary>L'ordine dei metodi è quello di Windows e non si può cambiare.</summary>
	[ComImport]
	[Guid("5cdf2c82-841e-4546-9722-0cf74078229a")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IVolume
	{
		void RegisterControlChangeNotify(nint notify);

		void UnregisterControlChangeNotify(nint notify);

		void GetChannelCount(out int count);

		void SetMasterVolumeLevel(float level, ref Guid context);

		void SetMasterVolumeLevelScalar(float level, ref Guid context);

		void GetMasterVolumeLevel(out float level);

		void GetMasterVolumeLevelScalar(out float level);

		void SetChannelVolumeLevel(int channel, float level, ref Guid context);

		void SetChannelVolumeLevelScalar(int channel, float level, ref Guid context);

		void GetChannelVolumeLevel(int channel, out float level);

		void GetChannelVolumeLevelScalar(int channel, out float level);

		void SetMute(int mute, ref Guid context);
	}
}
