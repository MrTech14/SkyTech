using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using SkyTech.Core;
using Windows.Media.SpeechSynthesis;

namespace SkyTech.App;

/// <summary>Legge le risposte con le voci di Windows, per le intelligenze artificiali che non parlano.</summary>
public static class Speech
{
	/// <summary>Suono a 24 kHz, mono, 16 bit. Vuoto se in Windows manca una voce per quella lingua.</summary>
	public static async Task<byte[]> SayAsync(string text, CancellationToken ct)
	{
		string lang = Tongue.Rtl(text) ? "ar" : ((Tongue.Now == "ar") ? "en" : Tongue.Now);
		VoiceInformation? voice = SpeechSynthesizer.AllVoices.FirstOrDefault((VoiceInformation v) => v.Language.StartsWith(lang, StringComparison.OrdinalIgnoreCase));
		if (voice == null)
		{
			return Array.Empty<byte>();
		}
		using SpeechSynthesizer synth = new SpeechSynthesizer { Voice = voice };
		using SpeechSynthesisStream spoken = await synth.SynthesizeTextToStreamAsync(text);
		using Stream stream = spoken.AsStreamForRead();
		using MemoryStream copy = new MemoryStream();
		await stream.CopyToAsync(copy, ct);
		copy.Position = 0L;
		using WaveFileReader wave = new WaveFileReader(copy);
		IWaveProvider ready = new WdlResamplingSampleProvider(wave.ToSampleProvider(), 24000).ToWaveProvider16();
		using MemoryStream sound = new MemoryStream();
		byte[] part = new byte[9600];
		int read;
		while ((read = ready.Read(part, 0, part.Length)) > 0)
		{
			sound.Write(part, 0, read);
		}
		return sound.ToArray();
	}
}
