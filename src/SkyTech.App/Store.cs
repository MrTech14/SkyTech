using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using SkyTech.Core;

namespace SkyTech.App;

public static class Store
{
	public static readonly string Dir = Environment.GetEnvironmentVariable("SKYTECH_DATA") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SkyTech");

	private static readonly JsonSerializerOptions Opt = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	private static readonly Lock Gate = new Lock();

	private static string FilePath => Path.Combine(Dir, "impostazioni.json");

	public static Settings Load()
	{
		try
		{
			string text = Path.Combine(Path.GetDirectoryName(Dir), "Tuffo", "impostazioni.json");
			int num;
			string path;
			if (!File.Exists(FilePath))
			{
				num = (File.Exists(text) ? 1 : 0);
				if (num != 0)
				{
					path = text;
					goto IL_003a;
				}
			}
			else
			{
				num = 0;
			}
			path = FilePath;
			goto IL_003a;
			IL_003a:
			Settings settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? Fresh();
			if (num != 0)
			{
				if (settings.Name == "Tuffo")
				{
					settings.Name = new Settings().Name;
				}
				Save(settings);
			}
			return Migrate(settings);
		}
		catch
		{
			return Fresh();
		}
	}

	/// <summary>Primo avvio: menu nella lingua di Windows, in inglese se non c'è.</summary>
	private static Settings Fresh()
	{
		string lang = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
		return new Settings
		{
			Version = 4,
			Ui = ((lang == "it" || lang == "ar") ? lang : "en")
		};
	}

	/// <summary>Aggiorna i vecchi valori predefiniti, senza toccare quelli scelti dalla persona.</summary>
	private static Settings Migrate(Settings s)
	{
		if (s.Version < 2)
		{
			if (s.GeminiFinder == "gemini-3.8-flash")
			{
				s.GeminiFinder = new Settings().GeminiFinder;
			}
		}
		if (s.Version < 3)
		{
			// Il ragionamento dal vivo costava circa 7 secondi prima della prima azione.
			s.Thinking = Thinking.Veloce;
			s.Version = 3;
			Save(s);
		}
		if (s.Version < 4)
		{
			s.Version = 4;
			Save(s);
		}
		return s;
	}

	public static void Save(Settings s)
	{
		Directory.CreateDirectory(Dir);
		File.WriteAllText(FilePath, JsonSerializer.Serialize(s, Opt));
	}

	private static string PlansPath => Path.Combine(Dir, "compiti.json");

	public static List<Plan> LoadPlans()
	{
		try
		{
			return JsonSerializer.Deserialize<List<Plan>>(File.ReadAllText(PlansPath)) ?? new List<Plan>();
		}
		catch
		{
			return new List<Plan>();
		}
	}

	public static void SavePlans(List<Plan> plans)
	{
		Directory.CreateDirectory(Dir);
		File.WriteAllText(PlansPath, JsonSerializer.Serialize(plans, Opt));
	}

	public static string Protect(string v)
	{
		if (v.Length != 0)
		{
			return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(v), null, DataProtectionScope.CurrentUser));
		}
		return "";
	}

	public static string Reveal(string v)
	{
		if (v.Length == 0)
		{
			return "";
		}
		try
		{
			return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(v), null, DataProtectionScope.CurrentUser));
		}
		catch
		{
			return "";
		}
	}

	public static void Log(string line)
	{
		try
		{
			using (Gate.EnterScope())
			{
				Directory.CreateDirectory(Dir);
				string text = Path.Combine(Dir, "diario.txt");
				if (File.Exists(text) && new FileInfo(text).Length > 500000)
				{
					File.Delete(text);
				}
				File.AppendAllText(text, $"{DateTime.Now:HH:mm:ss.fff} {line}{Environment.NewLine}");
			}
		}
		catch
		{
		}
	}
}
