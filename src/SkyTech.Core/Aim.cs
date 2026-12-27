using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SkyTech.Core;

/// <summary>Trova un elemento dal suo nome.</summary>
public static partial class Aim
{
	/// <summary>Lo stesso pulsante nelle lingue dell'app: la persona può parlare in arabo con un sito in italiano.</summary>
	private static readonly string[][] Same = new[]
	{
		new[] { "notifiche", "notifications", "الاشعارات", "اشعارات" },
		new[] { "home", "home page", "pagina iniziale", "الصفحة الرئيسية", "الرئيسية" },
		new[] { "impostazioni", "settings", "الاعدادات", "اعدادات" },
		new[] { "messaggi", "messages", "الرسائل", "رسائل" },
		new[] { "profilo", "il tuo profilo", "profile", "your profile", "الملف الشخصي", "البروفايل" },
		new[] { "menu", "menu principale", "main menu", "القائمة" },
		new[] { "commenti", "comments", "التعليقات", "الكومنتات" },
		new[] { "iscrizioni", "subscriptions", "الاشتراكات" },
		new[] { "cronologia", "history", "السجل" },
		new[] { "nuovo progetto", "new project", "مشروع جديد" },
		new[] { "nuova chat", "new chat", "محادثة جديدة", "دردشة جديدة", "شات جديد" },
		new[] { "importa", "import", "استيراد" },
		new[] { "salva", "save", "حفظ", "احفظ" }
	}.Select((string[] g) => g.Select(Plain).ToArray()).ToArray();

	[GeneratedRegex("^(apri(mi)?|premi|clicca|schiaccia|tocca|seleziona|vai (su|a|in)|open|click|press|tap|select|go to|افتح(لي)?|دوس|اضغط|انقر|اختار|روح)( (su|sul|sulla|sulle|sui|on|the|على|علي|ل))? (il |la |le |lo |i |gli |l')?")]
	private static partial Regex Verb();

	/// <summary>Parole che da sole possono voler dire altro, o che chiudono e mandano: le valuta il modello.</summary>
	[GeneratedRegex("^(avanti|indietro|next|back|si|no|yes|annulla|cancel|chiudi|close|altro|more|invia|send|التالي|رجوع|نعم|لا|الغاء|اغلاق|ارسال)$")]
	private static partial Regex Vague();

	[GeneratedRegex("\\s*([(,:–|].*|\\d+\\+?)$")]
	private static partial Regex Extra();

	private static string Plain(string s)
	{
		return AppNames.Plain(Instant.Clean(s));
	}

	/// <summary>L'elemento che la persona ha chiamato per nome; null se non c'è o se ce n'è più di uno.</summary>
	public static UiElement? Called(string said, IReadOnlyList<UiElement> elements)
	{
		string text = Plain(Verb().Replace(Instant.Clean(said), ""));
		if (text.Length < 3 || text.Split(' ').Length > 5 || Vague().IsMatch(text))
		{
			return null;
		}
		string[] names = Same.FirstOrDefault((string[] g) => g.Contains(text)) ?? new string[1] { text };
		List<UiElement> found = elements.Where((UiElement e) => names.Contains(Plain(Extra().Replace(e.Name, "")))).ToList();
		return (found.Count == 1) ? found[0] : null;
	}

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
