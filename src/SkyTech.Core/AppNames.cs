using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SkyTech.Core;

/// <summary>Trova l'app giusta tra quelle installate, anche se il nome è abbreviato, sbagliato di poco o detto in arabo.</summary>
public static partial class AppNames
{
	public const int Enough = 55;

	private static readonly Dictionary<string, string> Other = new Dictionary<string, string>
	{
		["vscode"] = "visual studio code", ["vs code"] = "visual studio code", ["code"] = "visual studio code",
		["whatsup"] = "whatsapp", ["wapp"] = "whatsapp", ["chat gpt"] = "chatgpt", ["ps"] = "photoshop",
		["يوتيوب"] = "youtube", ["واتساب"] = "whatsapp", ["واتس اب"] = "whatsapp", ["واتس"] = "whatsapp", ["كروم"] = "chrome", ["جوجل كروم"] = "google chrome",
		["كلود"] = "claude", ["شات جي بي تي"] = "chatgpt", ["جيميني"] = "gemini", ["تيليجرام"] = "telegram", ["تليجرام"] = "telegram", ["تلجرام"] = "telegram",
		["ديسكورد"] = "discord", ["سبوتيفاي"] = "spotify", ["ستيم"] = "steam", ["انستجرام"] = "instagram", ["انستا"] = "instagram", ["فيسبوك"] = "facebook", ["ماسنجر"] = "messenger",
		["وورد"] = "word", ["اكسل"] = "excel", ["اكسيل"] = "excel", ["باوربوينت"] = "powerpoint", ["بوربوينت"] = "powerpoint", ["اوتلوك"] = "outlook", ["تيمز"] = "teams", ["زووم"] = "zoom", ["زوم"] = "zoom",
		["فوتوشوب"] = "photoshop", ["بلندر"] = "blender", ["روبلوكس"] = "roblox", ["ماينكرافت"] = "minecraft", ["نتفليكس"] = "netflix", ["فايرفوكس"] = "firefox", ["ايدج"] = "edge", ["تيك توك"] = "tiktok",
	};

	[GeneratedRegex("^(l |il |lo |la |i |gli |le |un |una |the |my |mio |mia )*(app|applicazione|applicativo|programma|application|program|software|gioco|game|تطبيق|برنامج|التطبيق|البرنامج|لعبة) (di |del |della |of |بتاع )?|( app| applicazione| programma| application| program)$|^(il|lo|la|the|i|gli|le) |^l (?=\\p{L}{3})")]
	private static partial Regex Filler();

	[GeneratedRegex("\\b(uninstall|disinstalla|readme|leggimi|help|guida|manual|manuale|documentation|docs|release notes|website|sito web|faqs?|license|repair|ripristina)\\b")]
	private static partial Regex Extras();

	public static string Plain(string s)
	{
		StringBuilder b = new StringBuilder();
		foreach (char c in s.Normalize(NormalizationForm.FormD))
		{
			if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && c != 'ـ')
			{
				b.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
			}
		}
		return Regex.Replace(b.ToString(), " +", " ").Trim();
	}

	/// <summary>Toglie "l'app", "il programma" e traduce i soprannomi.</summary>
	public static string Wanted(string said)
	{
		string plain = Plain(said);
		string bare = Filler().Replace(plain, "").Trim();
		string text = (bare.Length > 0) ? bare : plain;
		return Other.TryGetValue(text, out string? real) ? real : text;
	}

	/// <summary>Da 0 a 100. Sotto <see cref="Enough"/> non è la stessa app.</summary>
	public static int Score(string wanted, string name)
	{
		string a = Wanted(wanted);
		string b = Plain(name);
		if (a.Length == 0 || b.Length == 0)
		{
			return 0;
		}
		int score = Raw(a, b);
		return (score > 0 && Extras().IsMatch(b) && !Extras().IsMatch(a)) ? Math.Max(0, score - 40) : score;
	}

	private static int Raw(string a, string b)
	{
		if (a == b)
		{
			return 100;
		}
		string[] x = a.Split(' ');
		string[] y = b.Split(' ');
		string ja = string.Concat(x);
		string jb = string.Concat(y);
		if (ja == jb)
		{
			return 98;
		}
		int extra = Math.Min(9, Math.Max(0, y.Length - x.Length));
		if (b.StartsWith(a + " ", StringComparison.Ordinal))
		{
			return 92 - extra;
		}
		if (x.All((string w) => y.Contains(w)))
		{
			return 84 - extra;
		}
		if (ja.Length >= 3 && jb.StartsWith(ja, StringComparison.Ordinal))
		{
			return 80 - extra;
		}
		if (jb.Length >= 4 && y.All((string w) => x.Contains(w)))
		{
			return 78 - Math.Min(9, x.Length - y.Length);
		}
		if (x.All((string w) => w.Length >= 3 && y.Any((string v) => v.StartsWith(w, StringComparison.Ordinal))))
		{
			return 74 - extra;
		}
		string initials = string.Concat(y.Select((string w) => w[0]));
		if (x.Length == 1 && a.Length is >= 3 and <= 5 && initials.StartsWith(a, StringComparison.Ordinal))
		{
			return 70;
		}
		if (ja.Length >= 5 && jb.Contains(ja))
		{
			return 66;
		}
		int allowed = (ja.Length >= 8) ? 2 : ((ja.Length >= 5) ? 1 : 0);
		if (allowed > 0)
		{
			int d = Math.Min(Distance(ja, jb), y.Where((string w) => w.Length >= 5).Select((string w) => Distance(ja, w)).DefaultIfEmpty(99).Min());
			if (d <= allowed)
			{
				return 64 - 4 * d;
			}
		}
		return 0;
	}

	/// <summary>Posizione dell'app migliore, oppure -1. Se due valgono uguale, le restituisce entrambe in <paramref name="tie"/>.</summary>
	public static int Best(string wanted, IReadOnlyList<string> names, out List<string> tie)
	{
		tie = new List<string>();
		var ranked = names.Select((string n, int i) => (Name: n, Index: i, Score: Score(wanted, n))).Where((r) => r.Score >= Enough).OrderByDescending((r) => r.Score).ThenBy((r) => r.Name.Length).ToList();
		if (ranked.Count == 0)
		{
			return -1;
		}
		if (ranked[0].Score < 98)
		{
			tie = ranked.Where((r) => r.Score == ranked[0].Score).Select((r) => r.Name).Distinct(StringComparer.OrdinalIgnoreCase).Take(6).ToList();
			if (tie.Count < 2)
			{
				tie.Clear();
			}
		}
		return ranked[0].Index;
	}

	/// <summary>Le app dal nome più vicino, da proporre quando nessuna corrisponde.</summary>
	public static List<string> Near(string wanted, IEnumerable<string> names, int count = 6)
	{
		string a = Wanted(wanted).Replace(" ", "");
		return names.Distinct(StringComparer.OrdinalIgnoreCase).Select((string n) =>
		{
			string b = Plain(n);
			double whole = Likeness(a, b.Replace(" ", ""));
			double word = b.Split(' ').Where((string w) => w.Length > 2).Select((string w) => Likeness(a, w)).DefaultIfEmpty(0.0).Max();
			return (Name: n, Value: Math.Max(whole, word));
		}).Where((r) => r.Value >= 0.45).OrderByDescending((r) => r.Value).Take(count).Select((r) => r.Name).ToList();
	}

	private static double Likeness(string a, string b)
	{
		int longest = Math.Max(a.Length, b.Length);
		return (longest == 0) ? 0.0 : (1.0 - (double)Distance(a, b) / (double)longest);
	}

	private static int Distance(string a, string b)
	{
		int[,] d = new int[a.Length + 1, b.Length + 1];
		for (int i = 0; i <= a.Length; i++)
		{
			d[i, 0] = i;
		}
		for (int j = 0; j <= b.Length; j++)
		{
			d[0, j] = j;
		}
		for (int i = 1; i <= a.Length; i++)
		{
			for (int j = 1; j <= b.Length; j++)
			{
				int cost = (a[i - 1] == b[j - 1]) ? 0 : 1;
				d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
				if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
				{
					d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
				}
			}
		}
		return d[a.Length, b.Length];
	}
}
