using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SkyTech.Core;

namespace SkyTech.App;

/// <summary>Che cosa è partito: serve a riconoscere la sua finestra e portarla davanti.</summary>
/// <param name="Back">Vero se era già aperto ed è tornato davanti, senza farne partire un altro.</param>
public sealed record Launched(string Error, string Name = "", string Id = "", string Exe = "", bool Web = false, bool Back = false);

public sealed class Apps
{
	private static readonly Dictionary<string, string> Alias = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["blocco note"] = "notepad",
		["notepad"] = "notepad",
		["المفكرة"] = "notepad",
		["calcolatrice"] = "calc",
		["calculator"] = "calc",
		["الآلة الحاسبة"] = "calc",
		["esplora file"] = "explorer",
		["esplora risorse"] = "explorer",
		["file explorer"] = "explorer",
		["explorer"] = "explorer",
		["paint"] = "mspaint",
		["gestione attività"] = "taskmgr",
		["task manager"] = "taskmgr",
		["prompt dei comandi"] = "cmd",
		["impostazioni"] = "ms-settings:",
		["impostazioni di windows"] = "ms-settings:",
		["settings"] = "ms-settings:",
		["الإعدادات"] = "ms-settings:",
		["microsoft store"] = "ms-windows-store:",
		["browser"] = "https://www.google.com",
		["chrome"] = "chrome",
		["google chrome"] = "chrome",
		["edge"] = "msedge",
		["microsoft edge"] = "msedge",
		["firefox"] = "firefox",
		["word"] = "winword",
		["excel"] = "excel",
		["powerpoint"] = "powerpnt"
	};

	private static readonly object Gate = new object();

	private static readonly ConcurrentDictionary<string, string> Exes = new ConcurrentDictionary<string, string>();

	private static Task<List<(string Name, string Id)>>? _installed;

	private static long _loadedAt;

	/// <summary>Legge l'elenco una volta sola, all'avvio: con molte app installate ci vogliono alcuni secondi.</summary>
	public static Task<List<(string Name, string Id)>> Installed(bool again = false)
	{
		lock (Gate)
		{
			if (_installed == null || (again && Environment.TickCount64 - _loadedAt > 20000))
			{
				_loadedAt = Environment.TickCount64;
				_installed = Load();
			}
			return _installed;
		}
	}

	private static Task<List<(string, string)>> Load()
	{
		TaskCompletionSource<List<(string, string)>> done = new TaskCompletionSource<List<(string, string)>>(TaskCreationOptions.RunContinuationsAsynchronously);
		Thread thread = new Thread(() =>
		{
			List<(string, string)> list = new List<(string, string)>();
			List<object> items = new List<object>();
			Stopwatch clock = Stopwatch.StartNew();
			try
			{
				dynamic val = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
				foreach (dynamic item in val.NameSpace("shell:AppsFolder").Items())
				{
					list.Add(((string)item.Name, (string)item.Path));
					items.Add(item);
				}
			}
			catch (Exception ex)
			{
				Store.Log("app installate: " + ex.GetType().Name);
			}
			Store.Log($"app installate: {list.Count} in {clock.ElapsedMilliseconds} ms");
			done.SetResult(list);
			// Il programma dietro a ogni collegamento: fa riconoscere la finestra giusta.
			for (int i = 0; i < items.Count; i++)
			{
				try
				{
					string exe = (((dynamic)items[i]).ExtendedProperty("System.Link.TargetParsingPath") as string) ?? "";
					if (exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
					{
						Exes[list[i].Item2] = Path.GetFileNameWithoutExtension(exe);
					}
				}
				catch
				{
				}
			}
		});
		thread.IsBackground = true;
		thread.SetApartmentState(ApartmentState.STA);
		thread.Start();
		return done.Task;
	}

	/// <param name="back">Riporta davanti ciò che è già aperto. Se risponde vero, non si avvia niente.</param>
	public Launched Launch(string what, Func<Launched, bool> back)
	{
		Launched Once(Launched app, Action start)
		{
			if (back(app))
			{
				return app with { Back = true };
			}
			start();
			return app;
		}
		what = what.Trim().Trim('"');
		if (what.Length == 0)
		{
			return new Launched("nothing to open");
		}
		try
		{
			if (Uri.TryCreate(what, UriKind.Absolute, out Uri result) && result.Scheme is "https" or "http" or "mailto" or "ms-settings" or "ms-windows-store")
			{
				return Once(new Launched("", what, Web: result.Scheme is "https" or "http"), () => Run(what));
			}
			if (Path.IsPathRooted(what) || what.StartsWith('%'))
			{
				string text = Environment.ExpandEnvironmentVariables(what);
				if (!File.Exists(text) && !Directory.Exists(text))
				{
					return new Launched("path not found: " + text);
				}
				Run(text);
				return new Launched("", Path.GetFileNameWithoutExtension(text));
			}
			if (Regex.IsMatch(what, "\\b(cartella|folder|فولدر|مجلد)\\b", RegexOptions.IgnoreCase) && Folder(what) is string named)
			{
				Run(named);
				return new Launched("", "", Exe: "explorer");
			}
			string wanted = AppNames.Wanted(what);
			if (Alias.TryGetValue(what, out string value) || Alias.TryGetValue(wanted, out value))
			{
				try
				{
					bool web = value.StartsWith("http");
					return Once(new Launched("", web ? value : what, Exe: value.Contains(':') ? "" : value, Web: web), () => Run(value));
				}
				catch (Win32Exception)
				{
				}
			}
			Launched found = Find(what, again: false);
			if (found.Id.Length == 0 && found.Error.Length == 0)
			{
				// Forse è stata installata da poco.
				found = Find(what, again: true);
			}
			if (found.Error.Length > 0)
			{
				return found;
			}
			if (found.Id.Length > 0)
			{
				return Once(found, () => Process.Start(new ProcessStartInfo("explorer.exe", "\"shell:AppsFolder\\" + found.Id + "\""))?.Dispose());
			}
			if (what.Contains('.') && !what.Contains(' ') && !what.Contains('\\') && Uri.TryCreate("https://" + what, UriKind.Absolute, out Uri _) && !what.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
			{
				return Once(new Launched("", "https://" + what, Web: true), () => Run("https://" + what));
			}
			if (Regex.IsMatch(what, "^[A-Za-z0-9_-]{2,30}$"))
			{
				try
				{
					// Programmi che Windows conosce per nome, come cmd o regedit.
					return Once(new Launched("", what, Exe: what), () => Run(what));
				}
				catch (Win32Exception)
				{
				}
			}
			if (Folder(what) is string folder)
			{
				Run(folder);
				return new Launched("", "", Exe: "explorer");
			}
			if (WinDesktop.TabNamed(what))
			{
				return new Launched("", what, Back: true);
			}
			if (Document(what) is string file)
			{
				Run(file);
				return new Launched("", Path.GetFileNameWithoutExtension(file));
			}
			List<string> near = AppNames.Near(what, Names());
			return new Launched("no app, folder, open tab or recent file is called \"" + what + "\". " + ((near.Count > 0) ? ("Similar installed apps: " + string.Join(", ", near) + ". If one is what the user meant, call open with that exact name. Otherwise tell") : "Tell") + " the user it is not installed, and offer its website. Do not look for it with the Windows search");
		}
		catch (Exception ex2)
		{
			return new Launched("could not open " + what + ": " + ex2.Message);
		}
	}

	private static readonly (string Pattern, string Path)[] Folders =
	{
		("^(download|downloads|scaricati|التنزيلات|الدونلود|تنزيلات)$", "shell:Downloads"),
		("^(documenti|documents|i miei documenti|المستندات|الملفات)$", "shell:Personal"),
		("^(immagini|foto|pictures|photos|الصور|صور)$", "shell:My Pictures"),
		("^(video|videos|الفيديوهات)$", "shell:My Video"),
		("^(musica|music|الموسيقى)$", "shell:My Music"),
		("^(desktop|scrivania|سطح المكتب)$", "shell:Desktop"),
		("^(cestino|recycle bin|trash|سلة المحذوفات|المحذوفات)$", "shell:RecycleBinFolder"),
		("^(questo pc|this pc|computer|il computer|الكمبيوتر)$", "shell:MyComputerFolder")
	};

	/// <summary>Le cartelle di Windows, chiamate come le chiama la persona, e quelle sue sul desktop o nei documenti.</summary>
	private static string? Folder(string what)
	{
		string name = Regex.Replace(what.Trim().ToLowerInvariant(), "\\b(la |il |le |i |the |my |mia |mie |miei )?(cartella|folder|فولدر|مجلد)( (dei|delle|di|degli|del|della|of))?\\b", " ");
		name = Regex.Replace(name.Trim(), "^(i|gli|le|il|la|the|my) ", "").Trim();
		foreach ((string pattern, string path) in Folders)
		{
			if (Regex.IsMatch(name, pattern))
			{
				return path;
			}
		}
		return Look(name, folders: true);
	}

	/// <summary>Un documento sul desktop, nei documenti o tra i download. Mai programmi o script.</summary>
	private static string? Document(string what)
	{
		return Look(Regex.Replace(what.Trim(), "^(il |la |the )?(file|documento|document|ملف) ", "", RegexOptions.IgnoreCase), folders: false);
	}

	private static string? Look(string name, bool folders)
	{
		if (AppNames.Plain(name).Length < 3)
		{
			return null;
		}
		EnumerationOptions options = new EnumerationOptions
		{
			RecurseSubdirectories = true,
			MaxRecursionDepth = 3,
			IgnoreInaccessible = true
		};
		string? best = null;
		int top = 84;
		DateTime latest = DateTime.MinValue;
		Stopwatch clock = Stopwatch.StartNew();
		foreach (string root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads") })
		{
			if (!Directory.Exists(root))
			{
				continue;
			}
			foreach (string path in folders ? Directory.EnumerateDirectories(root, "*", options) : Directory.EnumerateFiles(root, "*", options))
			{
				if (clock.ElapsedMilliseconds > 900)
				{
					return best;
				}
				if (Regex.IsMatch(path, "\\\\(node_modules|\\.git|bin|obj)\\\\|\\.(exe|com|bat|cmd|ps1|vbs|js|msi|reg|scr|hta|lnk|dll|tmp|ini)$", RegexOptions.IgnoreCase))
				{
					continue;
				}
				int score = AppNames.Score(name, folders ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path));
				if (score < top)
				{
					continue;
				}
				DateTime written = File.GetLastWriteTimeUtc(path);
				if (score > top || written > latest)
				{
					best = path;
					top = score;
					latest = written;
				}
			}
		}
		return best;
	}

	private static readonly Dictionary<string, string> Sites = new Dictionary<string, string>
	{
		["youtube"] = "https://www.youtube.com",
		["google"] = "https://www.google.com",
		["gmail"] = "https://mail.google.com",
		["google maps"] = "https://www.google.com/maps",
		["facebook"] = "https://www.facebook.com",
		["instagram"] = "https://www.instagram.com",
		["tiktok"] = "https://www.tiktok.com",
		["netflix"] = "https://www.netflix.com",
		["wikipedia"] = "https://www.wikipedia.org",
		["github"] = "https://github.com",
		["amazon"] = "https://www.amazon.it"
	};

	/// <summary>Per i comandi a voce immediati: il nome solo se è certo, altrimenti null e decide il modello.</summary>
	public static string? Known(string what)
	{
		string wanted = AppNames.Wanted(what);
		if (Alias.ContainsKey(what) || Alias.ContainsKey(wanted))
		{
			return what;
		}
		Task<List<(string Name, string Id)>> task = Installed();
		if (!task.IsCompletedSuccessfully)
		{
			return null;
		}
		List<string> names = task.Result.Where(((string Name, string Id) x) => !x.Id.Contains("://")).Select(((string Name, string Id) x) => x.Name).ToList();
		int i = AppNames.Best(what, names, out List<string> tie);
		if (i >= 0 && tie.Count < 2 && AppNames.Score(what, names[i]) >= 78)
		{
			return names[i];
		}
		return (i < 0 && Sites.TryGetValue(wanted, out string site)) ? site : null;
	}

	private static List<(string Name, string Id)> List(bool again)
	{
		Task<List<(string Name, string Id)>> task = Installed(again);
		// Un collegamento a una pagina web non è un'app: aprirebbe il browser.
		return task.Wait(6000) ? task.Result.Where(((string Name, string Id) x) => !x.Id.Contains("://")).ToList() : new List<(string, string)>();
	}

	private static List<string> Names()
	{
		return List(again: false).Select(((string Name, string Id) x) => x.Name).ToList();
	}

	private static Launched Find(string what, bool again)
	{
		List<(string Name, string Id)> list = List(again);
		int i = AppNames.Best(what, list.Select(((string Name, string Id) x) => x.Name).ToList(), out List<string> tie);
		if (i < 0)
		{
			return new Launched("");
		}
		if (tie.Count > 1)
		{
			return new Launched("more than one installed app matches \"" + what + "\": " + string.Join(", ", tie) + ". Call open with the exact name of the one the user meant");
		}
		return new Launched("", list[i].Name, list[i].Id, Exes.TryGetValue(list[i].Id, out string exe) ? exe : "");
	}

	private static void Run(string f)
	{
		Process.Start(new ProcessStartInfo(f)
		{
			UseShellExecute = true
		})?.Dispose();
	}
}
