using System.Text.RegularExpressions;

namespace SkyTech.Core;

/// <summary>Tasti e pulsanti che fanno una cosa e, premuti di nuovo, il suo contrario: play e pausa, muto, schermo intero.</summary>
public static partial class Switches
{
	private const string What = "( (il |lo |la |the |this |questo |questa )?(video|musica|canzone|film|audio|song|music|movie|الفيديو|الاغنية|الموسيقى|الفيلم|المقطع|الصوت))";

	[GeneratedRegex("^((play|riproduci|fai partire|fallo partire|falla partire|fai ripartire|fallo ripartire|metti play|premi play|شغل(ه|ها|و|لي|ي|يه|هولي|هالي)?)" + What + "?|(avvia|riprendi|continua|resume|كمل)" + What + ")( di nuovo| ancora| again| تاني| كمان)?$")]
	private static partial Regex PlayWords();

	[GeneratedRegex("^(pausa|pause|metti(lo|la)? in pausa|ferma(lo|la)?|blocca(lo|la)?|stoppa(lo|la)?|stop|وقف(ه|ها|و|لي|ي|يه|هولي|هالي)?|اقف|اوقف|ايقاف)" + What + "?( in pausa)?( di nuovo| ancora| again| تاني| كمان)?$")]
	private static partial Regex PauseWords();

	[GeneratedRegex("^(riproduci|play|riprendi|resume|pausa|pause|metti in pausa|تشغيل|[إا]يقاف مؤقت|[إا]يقاف)( il)?( video| الفيديو)?([ (].*(\\bk\\b|spazio|space|scorciatoia|shortcut|اختصار).*)?$|video player|player video|riproduttore video|مشغل", RegexOptions.IgnoreCase)]
	private static partial Regex PlayerButton();

	[GeneratedRegex("^(muto|disattiva (l')?audio|attiva (l')?audio|riattiva (l')?audio|mute|unmute|كتم( الصوت)?|[إا]لغاء كتم الصوت)([ (].*(\\bm\\b|scorciatoia|shortcut|اختصار).*)?$", RegexOptions.IgnoreCase)]
	private static partial Regex MuteButton();

	[GeneratedRegex("^((esci da|esci dalla modalità) )?(schermo intero|a schermo intero|(exit )?full ?screen|ingrandisci|ripristina|maximi[sz]e|restore|ملء الشاشة|تكبير|استعادة)([ (].*(\\bf\\b|scorciatoia|shortcut|اختصار).*)?$", RegexOptions.IgnoreCase)]
	private static partial Regex FullButton();

	[GeneratedRegex("youtube|netflix|vlc|spotify|prime video|twitch|disney|vimeo|film e tv|media player|raiplay|mediaset|anghami|shahid", RegexOptions.IgnoreCase)]
	private static partial Regex PlayerWindow();

	public static bool OnPlayer(Target t)
	{
		return PlayerWindow().IsMatch(t.Window) || PlayerWindow().IsMatch(t.Process);
	}

	/// <summary>Vero se la frase chiede solo di far partire ciò che c'è, falso se chiede solo di fermarlo, altrimenti null.</summary>
	public static bool? Wanted(string said)
	{
		string text = Instant.Clean(said);
		return PlayWords().IsMatch(text) ? true : (PauseWords().IsMatch(text) ? false : null);
	}

	[GeneratedRegex("\\b(apri\\w*|avvi\\w*|metti\\w*|mettimi|fai partire|fammi (vedere|sentire|ascoltare)|riproduc\\w*|guard\\w*|ascolt\\w*|play|open|watch|listen|start|put on|شغل\\w*|افتح\\w*|هات\\w*|وريني|سمعني|عايز اسمع|عايز اشوف)\\b")]
	private static partial Regex StartVerb();

	[GeneratedRegex("\\b(video|film|canzon\\w*|musica|clip|puntata|episodio|song|music|movie|episode|(ال)?(فيديو|اغنية|اغاني|فيلم|موسيقى|مقطع|حلقة))\\b")]
	private static partial Regex Playable();

	[GeneratedRegex("\\b(paus\\w*|ferma\\w*|stop\\w*|blocca\\w*|chiud\\w*|scaric\\w*|elimin\\w*|carica\\w*|modific\\w*|close|download|delete|upload|edit|وقف\\w*|اقفل\\w*|نزل\\w*|احذف\\w*|امسح\\w*|ارفع\\w*)\\b")]
	private static partial Regex NotStart();

	/// <summary>Vero se chiede di aprire o mettere un video o una canzone: alla fine deve essere in riproduzione.</summary>
	public static bool WantsPlaying(string said)
	{
		string text = Instant.Clean(said);
		return StartVerb().IsMatch(text) && Playable().IsMatch(text) && !NotStart().IsMatch(text);
	}

	[GeneratedRegex("\\b(volume|audio|suono|sound|فوليوم|(ال)?صوت)\\b")]
	private static partial Regex Sound();

	[GeneratedRegex("\\b(alza\\w*|aumenta\\w*|su|sopra|piu (forte|alto)|up|louder|raise|increase|higher|علي\\w*|اعلى|ارفع\\w*|زود\\w*|عالي)\\b")]
	private static partial Regex Up();

	[GeneratedRegex("\\b(abbassa\\w*|diminuisci\\w*|riduci\\w*|giu|sotto|piu (basso|piano)|meno forte|down|lower|quieter|decrease|وطي\\w*|واطي|اوطى|نزل\\w*|اخفض\\w*|قلل\\w*)\\b")]
	private static partial Regex Down();

	[GeneratedRegex("\\b(unmute|riattiva\\w*|rimetti\\w*|attiva\\w*|accendi\\w*|turn on|رجع\\w*|شغل\\w*|افتح\\w*)\\b")]
	private static partial Regex SoundOn();

	[GeneratedRegex("\\b(muto|mute|togli\\w*|leva\\w*|disattiva\\w*|silenzia\\w*|spegni\\w*|turn off|اكتم\\w*|كتم|اقفل\\w*|سكت\\w*)\\b")]
	private static partial Regex SoundOff();

	[GeneratedRegex("\\b(al |a |il )?(massimo|max|maximum|full)\\b|للاخر|الاخر|اقصى|على الاخر")]
	private static partial Regex Most();

	[GeneratedRegex("\\b(meta|half|نص|النص)\\b")]
	private static partial Regex Half();

	/// <summary>Il volume di un video o di un sito è un'altra cosa: lì serve il comando del lettore.</summary>
	[GeneratedRegex("\\b(del|dello|della|di|sul|of|in|on|بتاع|في) ?(il |la |the )?(video|film|canzone|youtube|spotify|netflix|sito|pagina|scheda|site|tab|(ال)?(فيديو|يوتيوب|اغنية|فيلم|موقع))\\b|صوت (ال)?(فيديو|يوتيوب|اغنية|فيلم)")]
	private static partial Regex Elsewhere();

	/// <summary>Frasi che chiedono anche altro: le capisce il modello.</summary>
	[GeneratedRegex("\\b(e poi|poi|cerca|apri|scrivi|manda|invia|vai|quando|se|and then|then|search|write|send|بعدين|وبعد|ابحث|اكتب|ابعت|لو)\\b")]
	private static partial Regex More();

	/// <summary>
	/// Il volume del PC, detto come viene: "alza", "il volume del pc più forte", "volume 30", "وطي الصوت شوية".
	/// Restituisce up, down, mute, unmute, un numero da 0 a 100, oppure null se non parla di quello.
	/// </summary>
	public static string? Volume(string said)
	{
		string text = Instant.Clean(said).Replace('ù', 'u').Replace('à', 'a').Replace('ò', 'o');
		// "...del PC, non quello del video": conta ciò che viene prima.
		text = Regex.Replace(text, "(?<=\\S) (non|not|mica|مش)\\b.*$", "");
		int words = text.Split(' ', System.StringSplitOptions.RemoveEmptyEntries).Length;
		bool named = Sound().IsMatch(text);
		if (words == 0 || words > 10 || Elsewhere().IsMatch(text) || More().IsMatch(text) || (!named && !Regex.IsMatch(text, "^(alza(lo)?|abbassa(lo)?|(un po |molto )?piu (forte|piano)|meno forte|louder|quieter|علي(ه)? ?(شوية|كمان)?|وطي(ه)? ?(شوية|كمان)?|زود(ه)? ?(شوية|كمان)?)( un po| ancora| di piu| tanto| molto)?$")))
		{
			return null;
		}
		Match number = Regex.Match(text, "\\b(\\d{1,3})\\b");
		if (number.Success && int.Parse(number.Value) <= 100)
		{
			return number.Value;
		}
		if (Most().IsMatch(text) && !Down().IsMatch(text))
		{
			return "100";
		}
		if (Half().IsMatch(text))
		{
			return "50";
		}
		if (Up().IsMatch(text))
		{
			return "up";
		}
		if (Down().IsMatch(text))
		{
			return "down";
		}
		return SoundOff().IsMatch(text) ? "mute" : (SoundOn().IsMatch(text) ? "unmute" : null);
	}

	[GeneratedRegex("\\b(chiud\\w*|clos\\w*|اقفل\\w*|قفل\\w*|اغلق\\w*)")]
	private static partial Regex CloseWord();

	[GeneratedRegex("\\b(anche|pure|altr[ao]|ancora|also|too|another|again|كمان|برضه|تاني\\w*)\\b")]
	private static partial Regex OneMore();

	[GeneratedRegex("\\b(tutt\\w*|ogni|entramb\\w*|due|tre|quattro|cinque|all|every\\w*|both|two|three|كل\\w*|اتنين|جميع)\\b|\\d")]
	private static partial Regex Several();

	[GeneratedRegex("^(chiudi|close|اغلاق|إغلاق)( |$)", RegexOptions.IgnoreCase)]
	private static partial Regex CloseButton();

	/// <summary>Quante cose la persona ha chiesto di chiudere; null se non ne parla o se sono tante.</summary>
	public static int? Closings(string said)
	{
		string text = Instant.Clean(said);
		int asked = CloseWord().Count(text);
		return (asked == 0 || Several().IsMatch(text)) ? null : (asked + OneMore().Count(text));
	}

	/// <summary>Vero se il passo chiude una scheda o una finestra: ripetuto, ne chiude un'altra.</summary>
	public static bool Closes(Step s, Target t)
	{
		if (s.Do.Equals("keys", System.StringComparison.OrdinalIgnoreCase))
		{
			return (s.Keys ?? "").Replace(" ", "").ToLowerInvariant() is "ctrl+w" or "ctrl+f4" or "alt+f4" or "ctrl+shift+w";
		}
		return s.Do.Equals("click", System.StringComparison.OrdinalIgnoreCase) && (CloseButton().IsMatch(t.Name) || CloseButton().IsMatch(s.Name ?? ""));
	}

	/// <summary>Quale interruttore tocca questo passo: "play", "mute", "full" o null.</summary>
	public static string? Of(Step s, Target t)
	{
		if (s.Do.Equals("keys", System.StringComparison.OrdinalIgnoreCase))
		{
			bool player = OnPlayer(t);
			return (s.Keys ?? "").Trim().ToLowerInvariant() switch
			{
				"playpause" => "play",
				"space" or "k" => player ? "play" : null,
				"volumemute" => "mute",
				"m" => player ? "mute" : null,
				"f11" => "full",
				"f" => player ? "full" : null,
				_ => null
			};
		}
		if (!s.Do.Equals("click", System.StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		return PlayerButton().IsMatch(t.Name) ? "play" : (MuteButton().IsMatch(t.Name) ? "mute" : (FullButton().IsMatch(t.Name) ? "full" : null));
	}
}
