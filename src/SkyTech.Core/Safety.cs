using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace SkyTech.Core;

/// <summary>
/// Si chiede conferma solo per ciò che fa danni: pagare, eliminare, spegnere, togliere protezioni.
/// Pubblicare, inviare moduli, installare e firmare si chiedono solo se la persona non ne ha parlato.
/// Tutto il resto parte subito.
/// </summary>
public static partial class Safety
{
	private const RegexOptions Any = RegexOptions.IgnoreCase;

	[GeneratedRegex("\\b(acquista|compra|paga|pago|pagare|ordina (ora|e paga)|(effettua|conferma|invia|completa) (l'|il |un )?(ordine|acquisto|pagamento|bonifico)|abbonati|(trasferisci|invia) (denaro|soldi|fondi)|dona|buy|pay|purchase|(place|submit|complete|confirm) (your |my |the )?(order|purchase|payment)|(transfer|send) (money|funds)|donate|comprar|pagar|acheter|payer|commander|kaufen|bezahlen|bestellen|satın al|öde|купить|оплатить|заказать|شراء|اشتري?|ادفع|دفع|[إا]تمام (الطلب|الدفع)|تحويل (مبلغ|[أا]موال|فلوس)|تبرع)\\b|购买|支付|付款|下单|購入|支払|注文|구매|결제|^(trasferisci|transfer|تحويل)$", Any)]
	private static partial Regex PayWords();

	/// <summary>Su YouTube iscriversi è gratis; altrove di solito si paga.</summary>
	[GeneratedRegex("\\b(subscribe|اشترك|اشتراك)\\b", Any)]
	private static partial Regex SubscribeWords();

	[GeneratedRegex("pagament|bonific|checkout|payment|الدفع", Any)]
	private static partial Regex PayPage();

	[GeneratedRegex("^(conferma|confermo|autorizza|approva|confirm|authori[sz]e|approve|تأكيد|تاكيد|[أا]وافق)$", Any)]
	private static partial Regex PlainYes();

	[GeneratedRegex("\\b(elimina|eliminare|elimino|cancella|cancellare|svuota|svuotare|disinstalla|disinstallare|formatta|formattare|non salvare|ripristina (il |le )?(pc|computer|dispositivo|impostazioni)|rimuovi (l'|il |la |lo )?(account|app|applicazione|programma|utente|dispositivo|partizione)|sposta nel cestino|delete|erase|uninstall|wipe|discard|don't save|empty (the )?(trash|recycle bin|bin|folder)|format (disk|drive|volume)|factory reset|reset (this |the |your )?(pc|computer|device|settings)|remove (the |this |your )?(account|app|program|user|device|partition)|move to (the )?(trash|recycle bin)|eliminar|borrar|supprimer|effacer|löschen|excluir|apagar|sil|kaldır|удалить|стереть|حذف|[أا]حذف|مسح|امسح|[إا]زالة (الحساب|التطبيق|البرنامج)|[إا]لغاء التثبيت|[إا]فراغ|تهيئة|عدم الحفظ)\\b|删除|刪除|卸载|清空|削除|삭제", Any)]
	private static partial Regex DeleteWords();

	/// <summary>"Cancella ricerca", "Rimuovi filtri": svuotano un campo, non eliminano niente.</summary>
	[GeneratedRegex("ricerc|search|filtr|filter|\\b(testo|text|zoom|campo|field|selezione|selection|query)\\b|formatta(zione|re il testo)|formatting|البحث|النص|التصفية", Any)]
	private static partial Regex OnlyClears();

	[GeneratedRegex("\\b((arresta|spegni|riavvia|iberna)( il| questo)? (sistema|pc|computer|dispositivo)|(aggiorna e|update and) (arresta|riavvia|spegni|restart|shut down)|shut ?down|log ?off|[إا]يقاف (ال)?تشغيل( الكمبيوتر| الجهاز)?$|[إا]عادة تشغيل (الكمبيوتر|الجهاز))", Any)]
	private static partial Regex PowerWords();

	/// <summary>Da soli vogliono dire spegnere il PC solo nei menu di Windows: altrove spengono una luce o un microfono.</summary>
	[GeneratedRegex("^(arresta|spegni|riavvia|riavvia ora|disconnetti|iberna|restart|restart now|sign out|hibernate|power off|تسجيل الخروج|[إا]عادة التشغيل)$", Any)]
	private static partial Regex PowerShort();

	[GeneratedRegex("^(startmenuexperiencehost|shellexperiencehost|shellhost|explorer|systemsettings|logonui)$", Any)]
	private static partial Regex Shell();

	[GeneratedRegex("^(chiudi sessione di windows|arresto di windows|arresta il sistema|shut down windows|[إا]يقاف تشغيل windows)", Any)]
	private static partial Regex PowerWindow();

	[GeneratedRegex("\\b(esegui comunque|installa comunque|run anyway|install anyway|تشغيل على أي حال)\\b|(disattiva|turn off|disable).*(protezion|protection|firewall|antivirus)", Any)]
	private static partial Regex GuardWords();

	[GeneratedRegex("^(pubblica|pubblica ora|post|posta|publish|publish now|tweet|twitta|(invia|submit)( (il |la |the |my |your )?(modulo|domanda|richiesta|candidatura|form|application|request))?|send|(firma|sign)( ora| now)?( (il |the )?(documento|contratto|document|contract))?|(installa|install)( ora| now)?|(accetta|accetto|accept|agree|i accept|i agree)\\b.*(termini|condizion|contratt|licenz|terms|licen[cs]e|agreement|conditions).*|publicar|publier|veröffentlichen|enviar|envoyer|senden|absenden|instalar|installer|installieren|gönder|yükle|paylaş|отправить|опубликовать|установить|نشر|[أا]نشر|[إا]رسال|تقديم|توقيع|تثبيت|发送|發送|发布|送信|投稿|安装|보내기|설치)$", Any)]
	private static partial Regex BigWords();

	/// <summary>Parole con cui la persona chiede lei di inviare, pubblicare, installare o firmare.</summary>
	[GeneratedRegex("\\b(invi|mand|spedi|inoltr|pubblic|condivid|post|firm|accett|install|scaric|registr|iscriv|consegn|send|submit|publish|share|accept|agree|sign|download|setup|envi|envoy|publi|senden|sende|gönder|отправ|опублик|установ)|بعت|ابعث|رسل|نشر|انشر|شارك|قدم|سجل|ثبت|تثبيت|نزل|وافق|وقع|发|送|安装|投稿|보내|설치", Any)]
	private static partial Regex Meant();

	[GeneratedRegex("\\b(invia|inviare|send|send message|reply all|enviar|envoyer|senden|absenden|gönder|отправить|[إا]رسال|[أا]رسل|ابعت)\\b|发送|發送|送信|보내기|전송", Any)]
	private static partial Regex SendWords();

	[GeneratedRegex("whatsapp|telegram|discord|slack|teams|messenger|signal|skype|instagram|linkedin|gmail|outlook|thunderbird|\\bclaude\\b|chatgpt|\\bgemini\\b|copilot|perplexity|deepseek|\\bposta\\b|\\bmail\\b|messag|واتساب|واتس اب|تيليجرام|تليجرام|ماسنجر|كلود|رسائل|بريد", Any)]
	private static partial Regex ChatApps();

	/// <summary>Campi in cui Invio cerca o apre una pagina: non spedisce niente.</summary>
	[GeneratedRegex("\\b(cerca|ricerca|search|find|indirizz\\w*|address|url|buscar|pesquisar|rechercher|suchen|ara|поиск|بحث|ابحث|البحث)\\b|搜索|検索|검색", Any)]
	private static partial Regex SearchField();

	[GeneratedRegex("messag|scrivi|reply|rispond|write|prompt|mensaj|mensag|nachricht|mesaj|сообщ|رسالة|اكتب|消息|メッセージ|메시지", Any)]
	private static partial Regex MessageField();

	[GeneratedRegex("^(cmd|powershell|pwsh|windowsterminal|wt|conhost|bash|wsl|mintty|openconsole)$", Any)]
	private static partial Regex Terminals();

	[GeneratedRegex("\\bclaude\\b|chatgpt|\\bgemini\\b|copilot|perplexity|deepseek|كلود", Any)]
	private static partial Regex Assistants();

	[GeneratedRegex("whatsapp|telegram|discord|slack|teams|messenger|signal|skype|instagram|linkedin|gmail|outlook|thunderbird|\\bposta\\b|\\bmail\\b|واتساب|واتس اب|تيليجرام|تليجرام|ماسنجر", Any)]
	private static partial Regex PeopleApps();

	/// <summary>
	/// Comandi che cancellano o cambiano il sistema. I nomi brevi contano solo dove inizia un comando:
	/// "del" e "format" sono anche parole normali.
	/// </summary>
	[GeneratedRegex("(^|[;&|(\\n]\\s*|\\b(sudo|xargs|cmd(\\.exe)? /[ck]|(powershell|pwsh)(\\.exe)?( -\\w+)*|bash -c|sh -c)\\s+[\"']?)(rm|rmdir|rd|del|erase|format|ri|dd|mkfs\\S*|diskpart|shutdown|logoff|cipher|takeown|icacls|bcdedit|vssadmin)\\b|\\b(remove-\\w+|clear-(disk|recyclebin|content)|format-volume|uninstall\\S*|(stop|restart)-computer|set-executionpolicy|set-mppreference|invoke-expression|reg (delete|add|import)|sc (delete|stop|config)|net user|schtasks|wsl --unregister|drop (table|database)|truncate table|git (reset --hard|clean|branch -D)|git push\\b.*(-f\\b|--force)|npm publish|find\\b.*-delete)|-enc(odedcommand)?\\b|>\\s*/dev/|\\|\\s*(iex|sh|bash|zsh|python3?)\\b", Any)]
	private static partial Regex Destructive();

	private static readonly string[] Risks = { "pay", "delete", "shutdown" };

	public static bool IsTerminal(Target t)
	{
		return Terminals().IsMatch(t.Process) || (t.Process.Equals("explorer", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(t.Window, "^(esegui|run|تشغيل)$", Any));
	}

	public static bool IsChat(Target t)
	{
		return !Terminals().IsMatch(t.Process) && (IsChatName(t.Process) || IsChatName(t.Window));
	}

	public static bool IsChatName(string name)
	{
		return ChatApps().IsMatch(name);
	}

	/// <summary>Chat con un assistente AI, non con una persona.</summary>
	private static bool IsAssistant(Target t)
	{
		return (Assistants().IsMatch(t.Process) || Assistants().IsMatch(t.Window)) && !PeopleApps().IsMatch(t.Process) && !PeopleApps().IsMatch(t.Window);
	}

	/// <param name="pending">Vero se in quella chat c'è un testo scritto e non ancora inviato.</param>
	/// <param name="ask">Le parole della persona.</param>
	/// <param name="shell">Ciò che è già scritto nel terminale e aspetta Invio.</param>
	public static Decision Check(Step s, Target t, bool pending = false, string ask = "", string shell = "")
	{
		string act = s.Do.ToLowerInvariant();
		string[] keys = Normalize(act == "keys" ? s.Keys : "");
		string typed = (act == "type") ? (s.Text ?? "") : "";
		bool click = act is "click" or "double_click";
		bool enter = (act == "type" && (s.Enter || typed.Contains('\n'))) || keys.Any((string k) => k.EndsWith("enter"));
		if (typed.Length > 0 && t.IsPassword)
		{
			return new Decision(Verdict.Deny, "è un campo password: lo deve compilare la persona");
		}
		bool search = SearchField().IsMatch(t.Name) && !MessageField().IsMatch(t.Name);
		bool send = click && ((t.Name.Length is > 0 and <= 80 && SendWords().IsMatch(t.Name)) || (pending && t.Name.Length == 0));
		if (IsChat(t) && ((enter && !search) || send))
		{
			// Aprire l'app non basta: mostra l'ultima chat usata, che può essere quella sbagliata.
			return string.IsNullOrWhiteSpace(s.To)
				? new Decision(Verdict.Deny, "not sent: set \"to\" to the exact name of the conversation that is open now, and check on screen that it is the one the user meant. If it is not, open the right one; if the user named only an assistant, start a new chat")
				: new Decision(Verdict.Allow, Sends: true, Assistant: IsAssistant(t));
		}
		if (s.Confirm != null && (Array.IndexOf(Risks, s.Risk ?? "") >= 0 || Consent.Heavy(s.Confirm)))
		{
			return new Decision(Verdict.Confirm, s.Confirm, Kind: s.Risk ?? "other");
		}
		if (click || (enter && act == "keys"))
		{
			string? kind = Danger(t, ask);
			if (kind != null)
			{
				return new Decision(Verdict.Confirm, Tongue.Of((kind == "pay") ? "Premo «{0}»: può costare denaro" : "Premo «{0}»", (t.Name.Length > 0) ? t.Name : t.Window), Kind: kind);
			}
		}
		if (enter && IsTerminal(t) && Destructive().IsMatch(shell + typed))
		{
			return new Decision(Verdict.Confirm, Tongue.Of("Eseguo un comando nel terminale") + ": " + Short(shell + typed), Kind: "command");
		}
		if (act == "drag" && DeleteWords().IsMatch(t.Name))
		{
			return new Decision(Verdict.Confirm, Tongue.Of("Trascino un elemento da eliminare"), Kind: "delete");
		}
		bool files = t.Process.Equals("explorer", StringComparison.OrdinalIgnoreCase);
		if (keys.Contains("shift+delete") && files)
		{
			return new Decision(Verdict.Confirm, Tongue.Of("Elimino in modo definitivo"), Kind: "delete");
		}
		if (files && (keys.Contains("delete") || keys.Contains("ctrl+d")))
		{
			return new Decision(Verdict.Confirm, Tongue.Of("Elimino i file selezionati"), Kind: "delete");
		}
		// Alt+F4 sul desktop apre la finestra per spegnere; Win+X, U è la scorciatoia dello stesso menu.
		if ((keys.Contains("alt+f4") && files && (t.Window is "" or "Program Manager")) || (keys.Contains("win+x") && keys.Contains("u")))
		{
			return new Decision(Verdict.Confirm, Tongue.Of("Spengo o riavvio il PC"), Kind: "shutdown");
		}
		// Uno script lancia comandi che non si vedono: parte da solo se l'ha nominato la persona.
		Match script = Regex.Match(s.Text ?? "", "([^\\\\/]+)\\.(bat|cmd|ps1|vbs|js|msi|reg|scr|hta)$", Any);
		if (act == "open" && script.Success && !AppNames.Plain(ask).Contains(AppNames.Plain(script.Groups[1].Value)))
		{
			return new Decision(Verdict.Confirm, Tongue.Of("Avvio {0}", Short(s.Text)), Kind: "run");
		}
		return new Decision(Verdict.Allow);
	}

	/// <summary>Il pulsante fa un danno? Titoli e collegamenti lunghi non sono pulsanti: "Come eliminare un file" si può aprire.</summary>
	private static string? Danger(Target t, string ask)
	{
		if (PowerWindow().IsMatch(t.Window))
		{
			return "shutdown";
		}
		string name = t.Name.Trim().Replace('’', '\'');
		if (name.Length is 0 or > 45 || name.Split(' ').Length > 7 || Regex.IsMatch(name, "^(come|perché|how|why|what|كيف|ازاي|إزاي|ليه)\\b|[?؟]", Any))
		{
			return null;
		}
		if (PayWords().IsMatch(name) || (SubscribeWords().IsMatch(name) && !t.Window.Contains("YouTube", StringComparison.OrdinalIgnoreCase)) || (PlainYes().IsMatch(name) && PayPage().IsMatch(t.Window)))
		{
			return "pay";
		}
		if (DeleteWords().IsMatch(name) && !OnlyClears().IsMatch(name))
		{
			return "delete";
		}
		if (PowerWords().IsMatch(name) || (PowerShort().IsMatch(name) && Shell().IsMatch(t.Process)))
		{
			return "shutdown";
		}
		if (GuardWords().IsMatch(name))
		{
			return "guard";
		}
		return (BigWords().IsMatch(name) && !Meant().IsMatch(ask)) ? "unasked" : null;
	}

	private static string[] Normalize(string? keys)
	{
		return (from k in (keys ?? "").ToLowerInvariant().Replace(" + ", "+").Replace("return", "enter")
				.Replace("control", "ctrl")
				.Replace("canc", "delete")
				.Replace("maiusc", "shift")
				.Split(new char[2] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries)
			select Regex.Replace(k, "\\bdel\\b", "delete")).ToArray();
	}

	private static string Short(string s)
	{
		return (s.Length <= 90) ? s : (s.Substring(0, 90) + "…");
	}
}
