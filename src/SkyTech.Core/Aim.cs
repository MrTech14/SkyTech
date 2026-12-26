using System;
using System.Collections.Generic;
using System.Linq;

namespace SkyTech.Core;

/// <summary>Trova un elemento dal suo nome.</summary>
public static class Aim
{
	/// <summary>L'elemento che corrisponde meglio; a parità, quello più vicino al punto indicato dal modello.</summary>
	/// <param name="near">Punto stimato dal modello, se c'è.</param>
	/// <param name="width">Larghezza dello schermo: un nome simile dall'altra parte non è quello giusto.</param>
	public static UiElement? Best(string name, IReadOnlyList<UiElement> elements, (int X, int Y)? near, int width)
	{
		string wanted = AppNames.Plain(name);
		if (wanted.Length == 0)
		{
			return null;
		}
		return (from e in elements
			let score = Score(wanted, AppNames.Plain(e.Name)) + ((e.Kind is "button" or "link" or "menu" or "tab" or "option") ? 2 : 0)
			let far = near.HasValue ? Math.Sqrt(Math.Pow(e.X - near.Value.X, 2.0) + Math.Pow(e.Y - near.Value.Y, 2.0)) : 0.0
			where score >= 100 || (score >= 70 && far <= (double)width * 0.35)
			orderby score - far * 40.0 / (double)Math.Max(1, width) descending
			select e).FirstOrDefault();
	}

	private static int Score(string wanted, string name)
	{
		if (name.Length == 0)
		{
			return 0;
		}
		if (name == wanted)
		{
			return 100;
		}
		if (wanted.Length >= 3 && (" " + name + " ").Contains(" " + wanted + " "))
		{
			return 85;
		}
		// Il modello descrive: "pulsante Invia in basso a destra".
		if (name.Length >= 3 && (" " + wanted + " ").Contains(" " + name + " "))
		{
			return 78;
		}
		string[] a = wanted.Split(' ').Where((string w) => w.Length > 2).Distinct().ToArray();
		string[] b = name.Split(' ').Where((string w) => w.Length > 2).Distinct().ToArray();
		int common = a.Intersect(b).Count();
		return (common >= 2 && common * 3 >= Math.Max(a.Length, b.Length) * 2) ? 72 : 0;
	}
}
