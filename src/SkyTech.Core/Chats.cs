using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SkyTech.Core;

/// <summary>Confronta la conversazione che il modello dice di usare con quella che si vede davvero aperta.</summary>
public static class Chats
{
	/// <summary>Vero se è la stessa, falso se è un'altra, null se non si riesce a capire.</summary>
	public static bool? Same(string wanted, string open)
	{
		string a = Plain(wanted);
		string b = Plain(open);
		if (b.Length == 0)
		{
			return null;
		}
		bool fresh = Regex.IsMatch(a, "\\b(nuova|nuovo|new)\\b") || wanted.Contains("جديد");
		if (b == "new")
		{
			return fresh;
		}
		if (a.Length == 0)
		{
			return null;
		}
		if (a == b || (a.Length >= 4 && b.Contains(a)) || (b.Length >= 4 && a.Contains(b)))
		{
			return true;
		}
		string[] x = a.Split(' ').Where((string w) => w.Length > 2).Distinct().ToArray();
		string[] y = b.Split(' ').Where((string w) => w.Length > 2).Distinct().ToArray();
		int common = x.Intersect(y).Count();
		return common > 0 && common * 2 >= Math.Max(x.Length, y.Length);
	}

	/// <summary>Vero se il nome si legge già nel titolo della finestra o nel campo in cui si scrive: non serve far guardare lo schermo al modello.</summary>
	public static bool Named(string wanted, params string[] seen)
	{
		string a = Plain(wanted);
		return a.Length >= 4 && !Safety.IsChatName(a) && seen.Any((string t) => (" " + Plain(t) + " ").Contains(" " + a + " "));
	}

	private static string Plain(string s)
	{
		StringBuilder stringBuilder = new StringBuilder();
		foreach (char c in s.Normalize(NormalizationForm.FormD))
		{
			if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
			{
				stringBuilder.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
			}
		}
		return Regex.Replace(stringBuilder.ToString(), "\\s+", " ").Trim();
	}
}
