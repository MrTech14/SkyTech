using System;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SkyTech.Core;

public static partial class Instant
{
	private static readonly (string Pattern, string Keys)[] Shortcuts = new (string, string)[18]
	{
		("(apri )?(una )?nuova scheda|new tab", "ctrl+t"),
		("riapri( la)? scheda|reopen tab", "ctrl+shift+t"),
		("(vai alla )?scheda (successiva|dopo)|prossima scheda|next tab", "ctrl+tab"),
		("(vai alla )?scheda (precedente|prima)|previous tab", "ctrl+shift+tab"),
		("(torna |vai )?indietro|(go )?back", "alt+left"),
		("(vai )?avanti|(go )?forward", "alt+right"),
		("aggiorna( la pagina)?|ricarica( la pagina)?|refresh|reload", "f5"),
		("schermo intero|full ?screen", "f11"),
		("(mostra|vai a)l? ?(il )?desktop|show desktop", "win+d"),
		("riduci( la finestra)?( a icona)?|minimize", "win+down"),
		("ingrandisci( la finestra)?|maximize", "win+up"),
		("zoom avanti|aumenta( lo)? zoom|zoom in", "ctrl+plus"),
		("zoom indietro|riduci( lo)? zoom|zoom out", "ctrl+minus"),
		("copia|copy", "ctrl+c"),
		("incolla|paste", "ctrl+v"),
		("annulla|undo", "ctrl+z"),
		("seleziona tutto|select all", "ctrl+a"),
		("canzone successiva|prossima canzone|next song", "nexttrack")
	};

	[GeneratedRegex("^(scorri|vai|scroll)( un po'?| tanto| molto)? (giù|giu|sotto|in basso|down|su|sopra|in alto|up)( tanto| molto| un po'?| a lot)?$")]
	private static partial Regex Scroll();

	[GeneratedRegex("^(premi|press) ([a-z0-9]+(\\s?\\+\\s?[a-z0-9]+)*)$")]
	private static partial Regex Press();

	[GeneratedRegex("^(apri|avvia|lancia|open|launch|start) (.{2,40})$")]
	private static partial Regex Open();

	[GeneratedRegex("[,;:]| e | ed | poi | con | per | su | nel | nella | and | then | with | in | on |^(il|la|lo|i|le|un|una|the|a|my|mio|mia) (file|cartella|documento|mail|email|foto|link|primo|prima|secondo|first|last|ultim)")]
	private static partial Regex Complex();

	[GeneratedRegex("^\\s*(stop|fermati|fermo|ferma|basta|aspetta|wait|وقف|وقّف|اقف|استنى|استنا|بس|بس كده|كفاية|خلاص|توقف|arrête|arrete|halt|stopp|detente|dur|стоп|стой|停|停止|やめて|멈춰|रुको)[\\s.!,،]*$", RegexOptions.IgnoreCase)]
	private static partial Regex StopWord();

	/// <summary>A voce solo cose innocue e riconoscibili dalla frase intera: il resto lo decide il modello.</summary>
	private static readonly (string Pattern, string Keys)[] Voice = new (string, string)[]
	{
		("(apri )?(una )?nuova scheda|(open a )?new tab|(افتح )?(تاب|تبويب) جديد(ة)?", "ctrl+t"),
		("(vai alla )?(prossima scheda|scheda successiva)|next tab|التاب (اللي بعده|التالي)", "ctrl+tab"),
		("(vai alla )?scheda precedente|previous tab|التاب (اللي قبله|السابق)", "ctrl+shift+tab"),
		("(torna|vai) indietro|go back|ارجع( لورا| ورا| للخلف)?", "alt+left"),
		("(aggiorna|ricarica) la pagina|(refresh|reload)( the page)?|(حدث|اعمل ريفريش ل?) ?الصفحة", "f5"),
		("(metti(lo)? a |a )?schermo intero|full ?screen|(ملء ال|كبر ال)?شاشة( كاملة)?|كبر الفيديو", "f11"),
		("(esci|togli)( da| dallo| lo)? schermo intero|exit full ?screen|صغر الفيديو", "esc"),
		("(mostra(mi)?|vai a)l? ?(il )?desktop|show (the )?desktop|(روح على |وريني )?سطح المكتب", "win+d"),
		("riduci( la finestra)? a icona|minimi[sz]e( the window)?|صغر الشاشة", "win+down"),
		("(ingrandisci|allarga) la finestra|maximi[sz]e( the window)?|كبر الشاشة", "win+up"),
		("(prossima canzone|canzone successiva)|next song|الاغنية (اللي بعدها|التالية)", "nexttrack")
	};

	[GeneratedRegex("^(apri|aprimi|apri mi|avvia|avviami|lancia|fammi aprire|vai su|portami su|passa a|open|open up|launch|start|go to|switch to|ouvre|abre|öffne|افتح لي|افتحي لي|افتحلي|افتحلى|افتحي|افتح|روحلي على|روحي على|روح على) (.{2,40})$")]
	private static partial Regex SpokenOpen();

	[GeneratedRegex("^(انزل|انزلي)( تحت| شوية)?$")]
	private static partial Regex ArabicDown();

	[GeneratedRegex("^(اطلع|اطلعي) فوق$")]
	private static partial Regex ArabicUp();

	[GeneratedRegex("\\b(per favore|per piacere|please|skytech|sky tech|ora|adesso|subito|من فضلك|لو سمحت|دلوقتي|تمام|ok|okay|allora|dai|ممتاز)\\b")]
	private static partial Regex Polite();

	/// <summary>La frase senza cortesie, punteggiatura e varianti di scrittura.</summary>
	public static string Clean(string said)
	{
		string text = Regex.Replace(said.ToLowerInvariant(), "[\u064B-\u0652\u0640]", "").Replace('أ', 'ا').Replace('إ', 'ا').Replace('آ', 'ا');
		text = Regex.Replace(text, "[^\\p{L}\\p{N}'+. -]+", " ").Trim(' ', '.', '-');
		return Regex.Replace(Polite().Replace(text, " "), "\\s+", " ").Trim();
	}

	private static Step? Control(string said)
	{
		if (Switches.Wanted(said) is bool play)
		{
			return new Step { Do = "media", Text = (play ? "play" : "pause") };
		}
		return (Switches.Volume(said) is string level) ? new Step { Do = "volume", Text = level } : null;
	}

	[GeneratedRegex("^(e )?(ancora|di piu|di più|un altro po|un po di più|un po di piu|di nuovo|again|more|a bit more|كمان|تاني|كمان شوية|شوية كمان|زيادة)( un po)?$")]
	private static partial Regex MoreOfIt();

	/// <summary>Vero se la persona vuole ancora la stessa cosa: "ancora", "di più", "كمان".</summary>
	public static bool Again(string said)
	{
		return MoreOfIt().IsMatch(Clean(said).Replace("'", ""));
	}

	[GeneratedRegex("(^| )(apri|avvia|cerca|scrivi|manda|invia|metti|vai|clicca|premi|chiudi|e|ed|o|poi|il|lo|la|i|gli|le|un|uno|una|di|del|della|a|al|alla|su|sul|sulla|in|nel|nella|con|per|che|the|a|an|to|of|on|in|and|then|with|for|open|search|write|send|click|افتح|ابحث|اكتب|ابعت|دوس|على|علي|في|من|عن|و|ثم|بعدين|ال)$")]
	private static partial Regex Unfinished();

	/// <summary>Vero se la frase è rimasta a metà: "apri", "cerca un", "افتح".</summary>
	public static bool Hanging(string said)
	{
		return Unfinished().IsMatch(Clean(said));
	}

	/// <summary>Il comando detto, se è di quelli da fare all'istante; altrimenti null.</summary>
	public static Step? Spoken(string said)
	{
		if (Control(said) is Step control)
		{
			return control;
		}
		string text = Clean(said);
		foreach ((string pattern, string keys) in Voice)
		{
			if (Regex.IsMatch(text, "^(" + pattern + ")$"))
			{
				return new Step { Do = "keys", Keys = keys };
			}
		}
		if (Scroll().IsMatch(text))
		{
			return Parse(text);
		}
		if (ArabicDown().IsMatch(text) || ArabicUp().IsMatch(text))
		{
			return new Step { Do = "scroll", Direction = (ArabicDown().IsMatch(text) ? "down" : "up"), Amount = 6 };
		}
		Match open = SpokenOpen().Match(text);
		if (open.Success && !Complex().IsMatch(open.Groups[2].Value) && !Regex.IsMatch(open.Groups[2].Value, " و\\p{L}"))
		{
			return new Step { Do = "open", Text = Regex.Replace(open.Groups[2].Value, "^(il |la |lo |l'|the )?((app|applicazione|programma|تطبيق|برنامج) )?(di )?", "") };
		}
		return null;
	}

	public static bool IsStop(string said)
	{
		return StopWord().IsMatch(said);
	}

	public static Step? Parse(string text)
	{
		if (Control(text) is Step control)
		{
			return control;
		}
		string text2 = Regex.Replace(text.Trim().ToLowerInvariant().TrimEnd(new char[2] { '.', '!' }), "\\s+", " ");
		(string, string)[] shortcuts = Shortcuts;
		for (int i = 0; i < shortcuts.Length; i++)
		{
			var (text3, keys) = shortcuts[i];
			if (Regex.IsMatch(text2, "^(" + text3 + ")$"))
			{
				return new Step
				{
					Do = "keys",
					Keys = keys
				};
			}
		}
		Match match = Scroll().Match(text2);
		if (match != null && match.Success)
		{
			Step step = new Step
			{
				Do = "scroll"
			};
			Step step2 = step;
			bool flag;
			switch (match.Groups[3].Value)
			{
			case "su":
			case "sopra":
			case "in alto":
			case "up":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			step2.Direction = (flag ? "up" : "down");
			int amount;
			if (text2.Contains("tanto") || text2.Contains("molto") || text2.Contains("a lot"))
			{
				amount = 15;
			}
			else
			{
				amount = (text2.Contains("un po") ? 2 : 6);
			}
			step.Amount = amount;
			return step;
		}
		Match match2 = Press().Match(text2);
		if (match2 != null && match2.Success)
		{
			return new Step
			{
				Do = "keys",
				Keys = match2.Groups[2].Value.Replace(" ", "")
			};
		}
		Match match3 = Open().Match(text2);
		if (match3 != null && match3.Success && !Complex().IsMatch(match3.Groups[2].Value))
		{
			return new Step
			{
				Do = "open",
				Text = Regex.Replace(match3.Groups[2].Value, "^(il|la|lo|l'|the) ?", "")
			};
		}
		return null;
	}

	public static async Task<bool> TryAsync(Step s, IDesktop d, CancellationToken ct, bool spoken = false)
	{
		_ = 2;
		try
		{
			if (Safety.Check(s, d.Focused()) is not { Verdict: Verdict.Allow, Sends: false })
			{
				return false;
			}
			switch (s.Do)
			{
			case "keys":
				// Su un video "schermo intero" vuol dire il video, non la finestra del browser.
				await d.PressAsync((s.Keys == "f11" && Switches.OnPlayer(d.Focused())) ? "f" : s.Keys, ct);
				return true;
			case "media":
				return await d.MediaAsync(s.Text == "play", false, ct);
			case "volume":
				return d.Volume(s.Text).Length > 0;
			case "scroll":
				var (num, num2, num3, num4) = d.Screen;
				await d.ScrollAsync(num + num3 / 2, num2 + num4 / 2, s.Direction, s.Amount, ct);
				return true;
			case "open":
			{
				string target = s.Text;
				if (spoken)
				{
					// A voce si apre subito solo ciò che si riconosce con certezza.
					target = d.Known(s.Text);
					if (target == null)
					{
						return false;
					}
				}
				return await d.OpenAsync(target, ct) == "";
			}
			default:
				return false;
			}
		}
		catch (Exception ex) when ((ex is FormatException || ex is InvalidOperationException) ? true : false)
		{
			return false;
		}
	}
}
