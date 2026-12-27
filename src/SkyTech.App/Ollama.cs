using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SkyTech.Core;

namespace SkyTech.App;

/// <summary>Avvia Ollama se è installato ma spento.</summary>
public static class Ollama
{
	/// <summary>Come WakeAsync, e intanto carica i modelli.</summary>
	public static async Task ReadyAsync(CancellationToken ct)
	{
		if (await WakeAsync(ct))
		{
			Task.Run(async () =>
			{
				using Local local = new Local();
				await local.WarmAsync(CancellationToken.None);
			});
		}
	}

	public static async Task<bool> WakeAsync(CancellationToken ct)
	{
		using Local local = new Local();
		if (await local.RunsAsync(ct))
		{
			return true;
		}
		string usual = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ollama", "ollama.exe");
		try
		{
			// Installato in un'altra cartella o su un altro disco: Windows lo trova per nome.
			Process.Start(new ProcessStartInfo(File.Exists(usual) ? usual : "ollama", "serve")
			{
				CreateNoWindow = true,
				UseShellExecute = false
			})?.Dispose();
		}
		catch (Win32Exception)
		{
			return false;
		}
		for (int i = 0; i < 20; i++)
		{
			await Task.Delay(500, ct);
			if (await local.RunsAsync(ct))
			{
				return true;
			}
		}
		return false;
	}
}
