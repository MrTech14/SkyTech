using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SkyTech.Core;

/// <summary>
/// La ricerca di Windows non si usa per aprire le app: il primo risultato è spesso una pagina web,
/// e i suoi risultati non si riescono a leggere. Qui quei passi diventano un "open" diretto.
/// </summary>
public static partial class SearchTrap
{
	[GeneratedRegex("^(win|lwin|windows|meta|super|cmd|win\\+s|win\\+q|windows\\+s|ctrl\\+esc)$", RegexOptions.IgnoreCase)]
	private static partial Regex StartKey();

	[GeneratedRegex("^((enter|return|invio|down|up|tab|esc|escape|space) ?)+$", RegexOptions.IgnoreCase)]
	private static partial Regex PickKeys();

	[GeneratedRegex("^(SearchHost|SearchApp|SearchUI)$", RegexOptions.IgnoreCase)]
	private static partial Regex SearchProcess();

	[GeneratedRegex("^(SearchHost|SearchApp|SearchUI|StartMenuExperienceHost)$", RegexOptions.IgnoreCase)]
	private static partial Regex StartProcess();

	[GeneratedRegex("\\b(app|applicazione|applicativo|programma|application|program|desktop app|تطبيق|برنامج|التطبيق|البرنامج)\\b", RegexOptions.IgnoreCase)]
	private static partial Regex AppWord();

	public static bool InSearch(string process)
	{
		return SearchProcess().IsMatch(process);
	}

	public static bool InStart(string process)
	{
		return StartProcess().IsMatch(process);
	}

	/// <summary>Sostituisce "premi Win, scrivi il nome, Invio" con "open nome".</summary>
	public static List<Step> Direct(IReadOnlyList<Step> steps)
	{
		List<Step> list = new List<Step>();
		for (int i = 0; i < steps.Count; i++)
		{
			if (!Is(steps[i], "keys") || !StartKey().IsMatch((steps[i].Keys ?? "").Replace(" ", "")))
			{
				list.Add(steps[i]);
				continue;
			}
			int j = i + 1;
			while (j < steps.Count && Is(steps[j], "wait"))
			{
				j++;
			}
			if (j >= steps.Count || !Is(steps[j], "type") || string.IsNullOrWhiteSpace(steps[j].Text))
			{
				list.Add(steps[i]);
				continue;
			}
			list.Add(new Step { Do = "open", Text = steps[j].Text.Trim() });
			i = j;
			// Anche Invio, frecce e attese servivano solo a scegliere il risultato.
			int last = i;
			for (int k = i + 1; k < steps.Count && (Is(steps[k], "wait") || (Is(steps[k], "keys") && PickKeys().IsMatch((steps[k].Keys ?? "").Trim()))); k++)
			{
				last = k;
			}
			i = last;
		}
		return list;
	}

	/// <summary>Se la persona ha chiesto l'app e il modello apre la pagina iniziale del suo sito, il nome da provare prima tra le app; altrimenti null.</summary>
	public static string? AppInstead(string ask, string? target)
	{
		if (!AppWord().IsMatch(ask) || !Uri.TryCreate(target ?? "", UriKind.Absolute, out Uri? uri) || (uri.Scheme != "https" && uri.Scheme != "http") || uri.AbsolutePath.Trim('/').Length > 0 || uri.Query.Length > 0)
		{
			return null;
		}
		string[] parts = uri.Host.Split('.');
		return (parts.Length >= 2) ? parts[parts.Length - 2] : null;
	}

	private static bool Is(Step s, string act)
	{
		return s.Do.Equals(act, StringComparison.OrdinalIgnoreCase);
	}
}
