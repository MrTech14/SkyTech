using System.Collections.Generic;

namespace SkyTech.Core;

/// <summary>
/// Lingua di menu, impostazioni e messaggi: italiano, inglese o arabo.
/// La chiave è il testo italiano; se manca una traduzione resta quello.
/// Non limita la lingua in cui si parla a SkyTech: quella è libera.
/// </summary>
public static class Tongue
{
	public static string Now { get; set; } = "it";

	public static bool RightToLeft => Now == "ar";

	public static bool Knows(string it)
	{
		return Words.ContainsKey(it);
	}

	public static string Of(string it, params object?[] with)
	{
		return In(Now, it, with);
	}

	public static string In(string lang, string it, params object?[] with)
	{
		string text = it;
		if (lang != "it" && Words.TryGetValue(it, out (string En, string Ar) w))
		{
			text = ((lang == "ar") ? w.Ar : w.En);
		}
		return (with.Length == 0) ? text : string.Format(text, with);
	}

	/// <summary>Nome in inglese, per i modelli.</summary>
	public static string Name(string lang)
	{
		return lang switch
		{
			"ar" => "Arabic",
			"en" => "English",
			_ => "Italian",
		};
	}

	/// <summary>Vero se la prima lettera è di una scrittura che va da destra a sinistra.</summary>
	public static bool Rtl(string t)
	{
		foreach (char c in t)
		{
			if (c is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFEFC')
			{
				return true;
			}
			if (char.IsLetter(c))
			{
				return false;
			}
		}
		return false;
	}

	private static readonly Dictionary<string, (string En, string Ar)> Words = new Dictionary<string, (string, string)>
	{
		// impostazioni
		["Impostazioni"] = ("Settings", "الإعدادات"),
		["Lingua"] = ("Language", "اللغة"),
		["Cervello"] = ("Brain", "العقل"),
		["Crea una chiave"] = ("Create a key", "إنشاء مفتاح"),
		["Chiave API"] = ("API key", "مفتاح API"),
		["Modello"] = ("Model", "النموذج"),
		["Comportamento"] = ("Behaviour", "طريقة العمل"),
		["Fa le cose per me"] = ("Does things for me", "ينفّذ بدلًا مني"),
		["Mi guida senza toccare nulla"] = ("Guides me, touches nothing", "يرشدني دون أن يلمس شيئًا"),
		["Ragionamento"] = ("Thinking", "التفكير"),
		["Veloce"] = ("Fast", "سريع"),
		["Ragionato"] = ("Careful", "متأنٍّ"),
		["Velocità del mouse e della scrittura"] = ("Mouse and typing speed", "سرعة الماوس والكتابة"),
		["Calma"] = ("Calm", "هادئ"),
		["Equilibrata"] = ("Balanced", "متوسط"),
		["Lingue che usi di più (facoltativo)"] = ("Languages you use most (optional)", "اللغات التي تستخدمها أكثر (اختياري)"),
		["Puoi parlargli o scrivergli in qualsiasi lingua: la riconosce da solo. Indicare qui le tue lo aiuta con accenti e dialetti."] = ("Speak or write to it in any language: it works out which one. Listing yours here helps with accents and dialects.", "تحدّث أو اكتب له بأي لغة، فهو يتعرّف عليها وحده. كتابة لغاتك هنا تساعده على فهم اللهجات."),
		["Usa un puntatore suo e lascia libero il mio mouse"] = ("Uses its own pointer and leaves my mouse free", "يستخدم مؤشرًا خاصًا به ويترك الماوس لي"),
		["La scorciatoia accende subito il microfono"] = ("The shortcut turns the microphone on right away", "الاختصار يشغّل الميكروفون فورًا"),
		["Rispondi anche a voce, non solo con il testo"] = ("Answers out loud too, not only in text", "يردّ بالصوت أيضًا، وليس بالنص فقط"),
		["Scrivi nel diario anche frasi e passi, per trovare gli errori. Resta sul tuo PC"] = ("Also write phrases and steps in the log, to find mistakes. It stays on your PC", "اكتب في السجل العبارات والخطوات أيضًا لاكتشاف الأخطاء. يبقى على جهازك"),
		["Vuoi che scriva nel diario anche le frasi e i passi? Serve a trovare gli errori. Resta sul tuo PC."] = ("Shall I also write phrases and steps in the log? It helps to find mistakes. It stays on your PC.", "هل أكتب في السجل العبارات والخطوات أيضًا؟ يساعد على اكتشاف الأخطاء. يبقى على جهازك."),
		["Sì"] = ("Yes", "نعم"),
		["No"] = ("No", "لا"),
		["Nome dell'assistente"] = ("Assistant's name", "اسم المساعد"),
		["Scorciatoia"] = ("Shortcut", "الاختصار"),
		["Istruzioni che valgono sempre"] = ("Instructions that always apply", "تعليمات تُطبَّق دائمًا"),
		["Salva"] = ("Save", "حفظ"),
		["Annulla"] = ("Cancel", "إلغاء"),
		["Ti indica dove cliccare, ma non usa mouse e tastiera."] = ("Shows you where to click, but does not use the mouse and keyboard.", "يوضّح لك أين تضغط، لكنه لا يستخدم الماوس ولا لوحة المفاتيح."),
		["Usa mouse e tastiera al posto tuo. Chiede solo prima di pagare, eliminare o spegnere il PC."] = ("Uses the mouse and keyboard for you. Asks only before paying, deleting or shutting down the PC.", "يستخدم الماوس ولوحة المفاتيح بدلًا منك، ولا يسألك إلا قبل الدفع أو الحذف أو إيقاف تشغيل الكمبيوتر."),
		["Pensa prima di ogni passo: alcuni secondi in più ogni volta. Solo per compiti difficili."] = ("Thinks before every step: a few extra seconds each time. Only for hard tasks.", "يفكّر قبل كل خطوة، ما يضيف بضع ثوانٍ كل مرة. للمهام الصعبة فقط."),
		["Agisce subito. Per le richieste lunghe prepara un piano mentre lavora."] = ("Acts at once. For long requests it prepares a plan while it works.", "ينفّذ فورًا، وفي الطلبات الطويلة يجهّز خطة أثناء العمل."),
		["Si paga a consumo: serve credito su platform.openai.com. L'abbonamento a ChatGPT non lo comprende."] = ("Pay as you go: you need credit on platform.openai.com. A ChatGPT subscription does not include it.", "الدفع حسب الاستخدام: تحتاج إلى رصيد على platform.openai.com. اشتراك ChatGPT لا يشمله."),
		["Voce e schermo in diretta. Ha un piano gratuito con un numero limitato di sessioni al giorno, ma lì Google può usare voce e schermate per migliorare i suoi prodotti. Con il piano a pagamento no."] = ("Live voice and screen. It has a free plan with a limited number of sessions a day, but there Google may use your voice and screenshots to improve its products. On the paid plan it does not.", "صوت وشاشة مباشرة. له خطة مجانية بعدد محدود من الجلسات يوميًا، لكن فيها قد تستخدم Google صوتك ولقطات الشاشة لتحسين منتجاتها. في الخطة المدفوعة لا يحدث ذلك."),
		["Altro"] = ("Other", "أخرى"),
		["Su questo PC (gratis)"] = ("On this PC (free)", "على هذا الكمبيوتر (مجانًا)"),
		["Gratis, senza chiave e senza Internet: voce e schermo non escono dal PC. È più semplice degli altri: va bene per aprire, cliccare, scrivere e trovare i pulsanti, meno per i lavori lunghi."] = ("Free, with no key and no Internet: voice and screen never leave the PC. It is simpler than the others: good for opening, clicking, typing and finding buttons, less so for long jobs.", "مجاني، بدون مفتاح وبدون إنترنت: الصوت والشاشة لا يخرجان من الكمبيوتر. أبسط من غيره: مناسب للفتح والضغط والكتابة وإيجاد الأزرار، وأقل للأعمال الطويلة."),
		["Prepara"] = ("Set up", "جهّز"),
		["Scarica Ollama"] = ("Download Ollama", "نزّل Ollama"),
		["Controllo…"] = ("Checking…", "جارٍ التحقق…"),
		["Preparo…"] = ("Setting up…", "جارٍ التجهيز…"),
		["Scarico {0}"] = ("Downloading {0}", "جارٍ تنزيل {0}"),
		["Serve Ollama, un programma gratuito. Installalo, poi premi Prepara."] = ("You need Ollama, a free program. Install it, then press Set up.", "تحتاج إلى Ollama، وهو برنامج مجاني. ثبّته ثم اضغط جهّز."),
		["Ollama è pronto. Premi Prepara: scarica i modelli una volta sola, fino a 4 GB."] = ("Ollama is ready. Press Set up: it downloads the models once, up to 4 GB.", "Ollama جاهز. اضغط جهّز: ينزّل النماذج مرة واحدة فقط، حتى 4 جيجابايت."),
		["Pronto: funziona anche senza Internet."] = ("Ready: it also works without Internet.", "جاهز: يعمل أيضًا بدون إنترنت."),
		["Pronto, ma solo scrivendo: la voce non ha risposto. Aggiorna Ollama e premi di nuovo Prepara."] = ("Ready, but only by typing: the voice did not answer. Update Ollama and press Set up again.", "جاهز، لكن بالكتابة فقط: الصوت لم يستجب. حدّث Ollama ثم اضغط جهّز مرة أخرى."),
		["Scaricato. Provo la voce: può volerci un minuto…"] = ("Downloaded. Testing the voice: it can take a minute…", "تم التنزيل. أجرّب الصوت: قد يستغرق دقيقة…"),
		["Sto ancora preparando: aspetta che finisca."] = ("Still setting up: wait until it finishes.", "ما زلت أجهّز: انتظر حتى ينتهي."),
		["Non riuscito: {0}"] = ("Failed: {0}", "لم ينجح: {0}"),
		["Prima premi Prepara."] = ("Press Set up first.", "اضغط جهّز أولًا."),
		["Su questo PC la voce non è pronta: aggiorna Ollama e premi di nuovo Prepara. Intanto puoi scrivere."] = ("Voice is not ready on this PC: update Ollama and press Set up again. Meanwhile you can type.", "الصوت غير جاهز على هذا الكمبيوتر: حدّث Ollama ثم اضغط جهّز مرة أخرى. يمكنك الكتابة الآن."),
		["L'intelligenza artificiale di questo PC non risponde. Apri le impostazioni e premi Prepara."] = ("The AI on this PC is not responding. Open the settings and press Set up.", "الذكاء الاصطناعي على هذا الكمبيوتر لا يستجيب. افتح الإعدادات واضغط جهّز."),
		["Parla pure"] = ("Go ahead, speak", "تفضل، تكلم"),
		["Di chi è questa chiave?"] = ("Whose key is this?", "لمن هذا المفتاح؟"),
		["Indirizzo del servizio"] = ("Service address", "عنوان الخدمة"),
		["Chiave riconosciuta: {0}"] = ("Key recognised: {0}", "تم التعرّف على المفتاح: {0}"),
		["Si paga a consumo su platform.claude.com, a parte rispetto all'abbonamento Claude."] = ("Pay as you go on platform.claude.com, separate from a Claude subscription.", "الدفع حسب الاستخدام على platform.claude.com، وهو منفصل عن اشتراك Claude."),
		["Incolla la chiave di un'altra intelligenza artificiale: SkyTech capisce da solo di chi è e sceglie il modello."] = ("Paste the key of another AI: SkyTech works out whose it is and picks the model.", "الصق مفتاح ذكاء اصطناعي آخر: يتعرّف SkyTech على صاحبه ويختار النموذج."),
		["Per ascoltarti usa la chiave Gemini o OpenAI che hai già messo."] = ("To hear you it uses the Gemini or OpenAI key you already added.", "لسماعك يستخدم مفتاح Gemini أو OpenAI الذي أضفته."),
		["Per parlargli serve anche una chiave Gemini, che è gratuita: scegli Gemini, incollala e poi torna qui. Senza, puoi scrivergli."] = ("To speak to it you also need a Gemini key, which is free: choose Gemini, paste it, then come back here. Without it, you can type.", "لتتحدث إليه تحتاج أيضًا إلى مفتاح Gemini، وهو مجاني: اختر Gemini والصقه ثم عد إلى هنا. بدونه يمكنك الكتابة."),
		["Per parlargli serve anche una chiave Gemini, che è gratuita. Intanto puoi scrivere."] = ("To speak to it you also need a Gemini key, which is free. Meanwhile you can type.", "لتتحدث إليه تحتاج أيضًا إلى مفتاح Gemini، وهو مجاني. يمكنك الكتابة الآن."),
		["Scegli di chi è la chiave, oppure scrivi l'indirizzo del servizio (https://…)."] = ("Choose whose key it is, or type the service address (https://…).", "اختر صاحب المفتاح، أو اكتب عنوان الخدمة (https://…)."),
		["Incolla la chiave API per continuare."] = ("Paste the API key to continue.", "الصق مفتاح API للمتابعة."),
		["Scorciatoia non valida. Esempio: ctrl+alt+space"] = ("Shortcut not valid. Example: ctrl+alt+space", "الاختصار غير صحيح. مثال: ctrl+alt+space"),

		// pannello e icona vicino all'orologio
		["Scrivi un comando"] = ("Type a command", "اكتب أمرًا"),
		["Scrivi cosa fare"] = ("Type what to do", "اكتب ما تريد"),
		["Chiedimi dove cliccare"] = ("Ask me where to click", "اسألني أين تضغط"),
		["Scrivi, oppure parla"] = ("Type, or speak", "اكتب أو تكلّم"),
		["Microfono"] = ("Microphone", "الميكروفون"),
		["Silenzia il microfono"] = ("Mute the microphone", "اكتم الميكروفون"),
		["Parla"] = ("Speak", "تكلّم"),
		["Nascondi"] = ("Hide", "إخفاء"),
		["Nascondi. Per riaprire usa la scorciatoia o l'icona vicino all'orologio"] = ("Hide. To reopen, use the shortcut or the icon near the clock", "إخفاء. لإعادة الفتح استخدم الاختصار أو الأيقونة بجانب الساعة"),
		["Riprendi"] = ("Resume", "متابعة"),
		["Ferma"] = ("Stop", "إيقاف"),
		["Ferma (oppure Esc due volte)"] = ("Stop (or press Esc twice)", "إيقاف (أو اضغط Esc مرتين)"),
		["Chiudi"] = ("Close", "إغلاق"),
		["Chiudi messaggio"] = ("Close the message", "إغلاق الرسالة"),
		["Apri"] = ("Open", "فتح"),
		["Esci"] = ("Quit", "خروج"),
		["Spazio"] = ("Space", "Space"),
		["{0} per iniziare"] = ("{0} to start", "اضغط {0} للبدء"),
		["Mi collego"] = ("Connecting", "جارٍ الاتصال"),
		["Ti ascolto"] = ("Listening", "أنا أسمعك"),
		["Dimmi pure"] = ("Go ahead", "تفضّل"),
		["Ci penso io"] = ("On it", "حاضر، أعمل عليه"),
		["Serve il tuo sì"] = ("I need your yes", "أحتاج موافقتك"),
		["In pausa"] = ("Paused", "متوقف مؤقتًا"),
		["Fatto"] = ("Done", "تم"),

		// azioni
		["Apro {0}"] = ("Opening {0}", "أفتح {0}"),
		["Clic{0}"] = ("Clicking{0}", "أضغط{0}"),
		["Clic destro{0}"] = ("Right click{0}", "ضغطة يمنى{0}"),
		["Scrivo"] = ("Typing", "أكتب"),
		["Premo {0}"] = ("Pressing {0}", "أضغط {0}"),
		["Ci ragiono"] = ("Thinking it over", "أفكّر في الأمر"),
		["Faccio partire"] = ("Playing", "أشغّل"),
		["Metto in pausa"] = ("Pausing", "أوقف مؤقتًا"),
		["Scorro"] = ("Scrolling", "أمرّر الصفحة"),
		["Trascino{0}"] = ("Dragging{0}", "أسحب{0}"),
		["Aspetto"] = ("Waiting", "أنتظر"),
		["Mi sposto"] = ("Moving", "أتحرك"),
		["Cerco {0}"] = ("Looking for {0}", "أبحث عن {0}"),
		["Controllo la chat"] = ("Checking the chat", "أتأكد من المحادثة"),

		// conferme
		["{0}. Procedo?"] = ("{0}. Shall I go ahead?", "{0}. هل أتابع؟"),
		["Sì, procedi"] = ("Yes, go ahead", "نعم، تابع"),
		["No, fermati"] = ("No, stop", "لا، توقف"),
		["Dì «sì» oppure «no»."] = ("Say “yes” or “no”.", "قل «نعم» أو «لا»."),
		["Dì «procedi» oppure «no»."] = ("Say “go ahead” or “no”.", "قل «موافق» أو «لا»."),
		["Ho sentito «{0}». "] = ("I heard “{0}”. ", "سمعت «{0}». "),
		["Non ho capito. "] = ("I didn't catch that. ", "لم أفهم. "),
		["Premo «{0}»"] = ("I'll press “{0}”", "سأضغط «{0}»"),
		["Premo «{0}»: può costare denaro"] = ("I'll press “{0}”: it may cost money", "سأضغط «{0}»: قد يكلّفك مالًا"),
		["Trascino un elemento da eliminare"] = ("I'll drag an item to delete it", "سأسحب عنصرًا لحذفه"),
		["Spengo o riavvio il PC"] = ("I'll turn off or restart the PC", "سأوقف تشغيل الكمبيوتر أو أعيد تشغيله"),
		["Eseguo un comando nel terminale"] = ("I'll run a command in the terminal", "سأنفّذ أمرًا في الطرفية"),
		["Elimino in modo definitivo"] = ("I'll delete it permanently", "سأحذفه نهائيًا"),
		["Elimino i file selezionati"] = ("I'll delete the selected files", "سأحذف الملفات المحددة"),
		["Avvio {0}"] = ("I'll run {0}", "سأشغّل {0}"),
		["Invio in «{0}»"] = ("I'll send to “{0}”", "سأرسل إلى «{0}»"),
		["Controlla che la chat aperta sia quella giusta"] = ("Check that the open chat is the right one", "تأكد أن المحادثة المفتوحة هي الصحيحة"),

		// di sua iniziativa
		["Compiti"] = ("Tasks", "المهام"),
		["Di sua iniziativa"] = ("On its own", "من تلقاء نفسه"),
		["Programmo: {0}"] = ("I'll schedule: {0}", "سأجدول: {0}"),
		["Promemoria"] = ("Reminder", "تذكير"),
		["ogni ora"] = ("every hour", "كل ساعة"),
		["ogni {0} ore"] = ("every {0} hours", "كل {0} ساعات"),
		["ogni {0} minuti"] = ("every {0} minutes", "كل {0} دقيقة"),
		["ogni giorno alle {0}"] = ("every day at {0}", "كل يوم الساعة {0}"),
		["nei giorni di lavoro alle {0}"] = ("on weekdays at {0}", "أيام العمل الساعة {0}"),
		["ogni {0} alle {1}"] = ("every {0} at {1}", "كل {0} الساعة {1}"),
		["Riepilogo del mattino"] = ("Morning brief", "ملخص الصباح"),
		["Riepilogo del mattino alle"] = ("Morning brief at", "ملخص الصباح الساعة"),
		["Apre Gmail e Google Calendar nel browser, li legge senza toccare niente e ti dice che cosa conta oggi."] = ("Opens Gmail and Google Calendar in the browser, reads them without touching anything and tells you what matters today.", "يفتح Gmail و Google Calendar في المتصفح، يقرأهما دون تغيير أي شيء ويخبرك بما يهم اليوم."),
		["Avvia SkyTech insieme a Windows"] = ("Start SkyTech with Windows", "شغّل SkyTech مع Windows"),
		["I compiti partono mentre il PC è acceso. Se lo stai usando, prima ti chiede. Pagamenti ed eliminazioni aspettano sempre il tuo sì."] = ("Tasks run while the PC is on. If you are using it, it asks first. Payments and deletions always wait for your yes.", "تعمل المهام أثناء تشغيل الكمبيوتر. إذا كنت تستخدمه يسألك أولًا. الدفع والحذف ينتظران موافقتك دائمًا."),
		["Nessun compito. Dillo a voce o scrivilo, per esempio: «ricordami tra 20 minuti di chiamare», «ogni giorno alle 18 controlla la posta e dimmi se c'è qualcosa di urgente»."] = ("No tasks. Say it or type it, for example: “remind me in 20 minutes to call”, “every day at 6 pm check my mail and tell me if anything is urgent”.", "لا توجد مهام. قلها أو اكتبها، مثلًا: «فكّرني بعد 20 دقيقة أتصل»، «كل يوم الساعة 6 شوف البريد وقول لي لو فيه حاجة مستعجلة»."),
		["Fallo ora"] = ("Do it now", "نفّذ الآن"),
		["Più tardi"] = ("Later", "لاحقًا"),
		["Elimina"] = ("Delete", "حذف"),
		["È ora: {0}"] = ("It's time: {0}", "حان الوقت: {0}"),
		["Buongiorno. Preparo il riepilogo di oggi?"] = ("Good morning. Shall I prepare today's brief?", "صباح الخير. أجهّز ملخص اليوم؟"),
		["Ora non valida. Esempio: 8:30"] = ("Time not valid. Example: 8:30", "الوقت غير صحيح. مثال: 8:30"),

		// problemi
		["Qualcosa è andato storto: {0}"] = ("Something went wrong: {0}", "حدث خطأ: {0}"),
		["{0} è già usata da un'altra app. Scegli un'altra scorciatoia."] = ("{0} is already used by another app. Choose another shortcut.", "الاختصار {0} يستخدمه تطبيق آخر. اختر اختصارًا مختلفًا."),
		["Nessun microfono: scrivimi pure"] = ("No microphone: type to me instead", "لا يوجد ميكروفون: اكتب لي"),
		["La chiave OpenAI non ha credito. L'abbonamento a ChatGPT non vale per l'API: puoi ricaricare su OpenAI oppure usare Gemini, che ha un piano gratuito."] = ("The OpenAI key has no credit. A ChatGPT subscription does not cover the API: top up on OpenAI, or use Gemini, which has a free plan.", "لا يوجد رصيد في مفتاح OpenAI. اشتراك ChatGPT لا يشمل الـ API: اشحن الرصيد على OpenAI أو استخدم Gemini، فله خطة مجانية."),
		["Usa Gemini"] = ("Use Gemini", "استخدم Gemini"),
		["Ricarica OpenAI"] = ("Top up OpenAI", "اشحن OpenAI"),
		["Hai raggiunto il limite della chiave Gemini. Il piano gratuito si rinnova ogni giorno: riprova più tardi."] = ("You have reached the limit of your Gemini key. The free plan renews every day: try again later.", "وصلت إلى حد استخدام مفتاح Gemini. الخطة المجانية تتجدد كل يوم: حاول لاحقًا."),
		["Vedi i limiti"] = ("See the limits", "عرض الحدود"),
		[Agent.QuotaText] = ("The API key has no credit left or has reached its usage limit.", "نفد رصيد مفتاح API أو وصل إلى حد الاستخدام."),
		[Agent.RateText] = ("Too many requests in a short time. Wait a minute and try again.", "طلبات كثيرة في وقت قصير. انتظر دقيقة ثم حاول مرة أخرى."),
		[Agent.KeyText] = ("The API key is not valid. Check it in the settings.", "مفتاح API غير صحيح. راجعه في الإعدادات."),
		[Agent.ModelText] = ("The chosen model is not available for this key. Change it in the settings.", "النموذج المختار غير متاح لهذا المفتاح. غيّره من الإعدادات."),
		[Agent.IdleText] = ("Session closed: it was no longer needed", "أُغلقت الجلسة لأنها لم تعد مطلوبة"),
		["Internet non risponde. Controlla la connessione."] = ("The internet is not responding. Check your connection.", "الإنترنت لا يستجيب. تحقق من الاتصال."),
		["La connessione si è chiusa: {0}"] = ("The connection closed: {0}", "انقطع الاتصال: {0}"),
		["La connessione si è chiusa."] = ("The connection closed.", "انقطع الاتصال."),
	};
}
