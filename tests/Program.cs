// Prove automatiche: un finto servizio parla lo stesso protocollo di Gemini Live e OpenAI Realtime. Nessuna chiave necessaria.
using System.Collections.Concurrent; using System.Diagnostics; using System.Net; using System.Net.WebSockets; using System.Text; using System.Text.Json.Nodes; using SkyTech.Core;

int bad = 0;
void Check(string name, bool ok, string extra = "") { Console.WriteLine((ok ? "ok    " : "ERRORE ") + name + (ok ? "" : "  " + extra)); if (!ok) bad++; }

async Task<(Agent, Fake, List<string>, FakeDesktop)> Boot(Settings s, Func<Fake, int, JsonObject, Task> script, HttpMessageHandler brain = null)
{
    var log = new List<string>(); var f = new Fake(script); var d = new FakeDesktop();
    Func<string, LiveClient> make = h => s.Provider == Provider.OpenAI ? new OpenAILive(s, "k", f.Uri) : new GeminiLive(s, "k", h, f.Uri);
    var a = new Agent(s, d, make, x => { lock (log) log.Add(x); }, brain == null ? null : new Brain(s, "k", brain, x => { lock (log) log.Add(x); }));
    await a.StartAsync(); return (a, f, log, d);
}
static async Task<bool> Until(Func<bool> f, int ms = 4000) { var c = Stopwatch.StartNew(); while (c.ElapsedMilliseconds < ms) { if (f()) return true; await Task.Delay(15); } return f(); }
static string Text(JsonObject m) => m["realtimeInput"]?["text"]?.ToString();
static JsonObject J(string s) => (JsonObject)JsonNode.Parse(s);
const string Ready = "{\"setupComplete\":{}}", Idle = "{\"serverContent\":{\"turnComplete\":true,\"interactionStatus\":\"IDLE\"}}", Busy = "{\"serverContent\":{\"turnComplete\":true,\"interactionStatus\":\"IN_PROGRESS\"}}";
static string Call(string id, string name, string args) => $"{{\"toolCall\":{{\"functionCalls\":[{{\"id\":\"{id}\",\"name\":\"{name}\",\"args\":{args}}}]}}}}";

// 1. impostazione della sessione
{
    JsonObject setup = null;
    var (a, f, log, d) = await Boot(new Settings { Thinking = Thinking.Ragionato }, async (x, n, m) => { if (m["setup"] is JsonObject o) { setup = (JsonObject)o.DeepClone(); await x.Send(Ready); } });
    await Until(() => a.State == AgentState.Ascolto);
    Check("Gemini: ragionamento acceso", setup?["generationConfig"]?["thinkingConfig"]?["thinkingLevel"]?.ToString() == "LOW", setup?.ToJsonString()[..200]);
    var tools = (JsonArray)setup["tools"][0]["functionDeclarations"];
    Check("Gemini: strumenti non bloccanti", tools.All(t => t["behavior"]?.ToString() == "NON_BLOCKING"));
    Check("strumento done presente", tools.Any(t => t["name"].ToString() == "done"));
    a.Stop();
    var (a2, f2, _, _) = await Boot(new Settings(), async (x, n, m) => { if (m["setup"] is JsonObject o) { setup = (JsonObject)o.DeepClone(); await x.Send(Ready); } });
    await Until(() => a2.State == AgentState.Ascolto);
    Check("Veloce (di partenza): nessuna attesa per ragionare", setup["generationConfig"]["thinkingConfig"] == null && ((JsonArray)setup["tools"][0]["functionDeclarations"]).All(t => t["behavior"] == null)); a2.Stop();
}
// 2. autonomia: si ferma a metà -> riceve il controllo -> finisce -> niente altri controlli
{
    var texts = new ConcurrentQueue<string>(); int results = 0; string closed = null;
    var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) =>
    {
        if (m["setup"] != null) await x.Send(Ready);
        if (Text(m) is string t) { texts.Enqueue(t); if (texts.Count == 1) await x.Send(Call("1", "act", "{\"steps\":[{\"do\":\"open\",\"text\":\"notepad\"},{\"do\":\"wait\",\"ms\":10}]}")); else await x.Send(Call("2", "act", "{\"steps\":[{\"do\":\"type\",\"text\":\"ciao\"}]}")); }
        if (m["toolResponse"] != null) { results++; if (results == 1) { await x.Send(Busy); await Task.Delay(900); await x.Send(Idle); } else if (results == 2) await x.Send(Call("3", "done", "{\"status\":\"complete\",\"summary\":\"Lista scritta\"}")); else await x.Send(Idle); }
    });
    a.Finished += (s, u) => closed = s;
    await Until(() => a.State == AgentState.Ascolto);
    a.Say("apri il blocco note e scrivi la lista della spesa");
    await Until(() => results == 1); await Task.Delay(800);
    Check("IN_PROGRESS non conta come fine", texts.Count == 1);
    Check("si ferma a metà: parte il controllo", await Until(() => texts.Count == 2) && texts.Last().StartsWith("[automatic check"));
    Check("la richiesta si chiude con done", await Until(() => closed == "Lista scritta"));
    await Task.Delay(1500);
    Check("dopo done nessun altro controllo", texts.Count == 2, string.Join("|", texts));
    Check("ha agito sul desktop", d.Did.SequenceEqual(new[] { "open notepad", "type ciao" }), string.Join(",", d.Did)); a.Stop();
}
// 3. al massimo tre controlli; un solo gesto semplice non ne riceve
{
    int texts = 0; int id = 0;
    var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) => { if (m["setup"] != null) await x.Send(Ready); if (Text(m) != null) { texts++; await x.Send(Call("" + ++id, "act", "{\"steps\":[{\"do\":\"keys\",\"keys\":\"f5\"}]}")); } if (m["toolResponse"] != null) await x.Send(Idle); });
    await Until(() => a.State == AgentState.Ascolto);
    a.Say("confronta tre siti e dimmi il prezzo"); await Task.Delay(5000);
    Check("massimo tre controlli", texts == 4, texts.ToString());
    a.Say("ricarica pagina"); await Task.Delay(1500);
    Check("comando semplice: nessun controllo", texts == 5, texts.ToString()); a.Stop();
}
// 4. ricerca lenta: non blocca le azioni e si ferma a 6 secondi
{
    var got = new ConcurrentDictionary<string, long>(); var c = Stopwatch.StartNew(); string find = null;
    var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) =>
    {
        if (m["setup"] != null) await x.Send(Ready);
        if (Text(m) != null) { c.Restart(); await x.Send(Call("f", "find", "{\"what\":\"il pulsante\"}")); await x.Send(Call("a", "act", "{\"steps\":[{\"do\":\"keys\",\"keys\":\"f5\"}]}")); }
        if (m["toolResponse"]?["functionResponses"]?[0] is JsonObject r) { got[r["id"].ToString()] = c.ElapsedMilliseconds; if (r["id"].ToString() == "f") find = r["response"].ToJsonString(); }
    }, new Slow());
    await Until(() => a.State == AgentState.Ascolto); a.Say("premi il pulsante giusto nella pagina");
    await Until(() => got.Count == 2, 9000);
    Check("l'azione non aspetta la ricerca", got.TryGetValue("a", out var ta) && ta < 1000, ta.ToString());
    Check("ricerca limitata a 6 s (prima 34 s)", got.TryGetValue("f", out var tf) && tf is > 5500 and < 7000, tf.ToString());
    Check("ricerca scaduta: usa la sua stima", find != null && find.Contains("your own estimate"), find); a.Stop();
}
// 5. il servizio rifiuta il ragionamento: riprova da solo senza
{
    var seen = new List<bool>(); var s = new Settings { Thinking = Thinking.Ragionato };
    var (a, f, log, d) = await Boot(s, async (x, n, m) => { if (m["setup"] is JsonObject o) { bool t = o["generationConfig"]["thinkingConfig"] != null; seen.Add(t); if (t) await x.Close("Request contains an invalid argument."); else await x.Send(Ready); } });
    Check("opzioni rifiutate dal servizio: riparte senza", await Until(() => a.State == AgentState.Ascolto) && seen.SequenceEqual(new[] { true, false }), string.Join(",", seen)); a.Stop();
}
// 5b. richiesta lunga: il piano si prepara in parallelo e arriva con un'azione successiva
{
    var results = new List<JsonObject>(); var at = new List<long>(); var c = Stopwatch.StartNew(); int id = 0;
    var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) =>
    {
        if (m["setup"] != null) await x.Send(Ready);
        if (Text(m) is string t && !t.StartsWith("[auto")) { c.Restart(); await x.Send(Call("" + ++id, "act", "{\"steps\":[{\"do\":\"keys\",\"keys\":\"f5\"}]}")); }
        if (m["toolResponse"]?["functionResponses"]?[0]?["response"] is JsonObject r) { lock (results) { results.Add((JsonObject)r.DeepClone()); at.Add(c.ElapsedMilliseconds); } if (id < 4) { await Task.Delay(500); await x.Send(Call("" + ++id, "act", "{\"steps\":[{\"do\":\"keys\",\"keys\":\"f5\"}]}")); } else if (id == 4) { id++; await x.Send(Call("fine", "done", "{\"status\":\"complete\",\"summary\":\"ok\"}")); } else await x.Send(Idle); }
    }, new Planning());
    await Until(() => a.State == AgentState.Ascolto); a.Say("cerca tre voli da Milano al Cairo e dimmi qual è il più economico"); await Until(() => results.Count >= 5, 8000);
    Check("prima azione subito, senza aspettare il piano", at.Count > 0 && at[0] < 900 && results[0]["plan"] == null, string.Join(",", at));
    Check("il piano arriva con un'azione dopo, una volta sola", results.Count(r => r["plan"]?.ToString() == "1. apri il sito") == 1, string.Join("|", log)); a.Stop();
}
// 5c. "done" insieme all'azione: niente controllo inutile. Se l'azione fallisce, invece, si riapre
{
    int texts = 0; string steps = "{\"do\":\"keys\",\"keys\":\"f5\"}"; int left = 0;
    var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) =>
    {
        if (m["setup"] != null) await x.Send(Ready);
        if (Text(m) != null) { texts++; if (texts < 3) { left = 2; await x.Send($"{{\"toolCall\":{{\"functionCalls\":[{{\"id\":\"d{texts}\",\"name\":\"done\",\"args\":{{\"status\":\"complete\",\"summary\":\"ok\"}}}},{{\"id\":\"a{texts}\",\"name\":\"act\",\"args\":{{\"steps\":[{steps}]}}}}]}}}}"); } }
        if (m["toolResponse"] != null && --left == 0) await x.Send(Idle);
    });
    await Until(() => a.State == AgentState.Ascolto); a.Say("apri la pagina di prova e ricaricala"); await Task.Delay(2000);
    Check("done insieme all'azione: nessun giro in più", texts == 1, texts.ToString());
    steps = "{\"do\":\"click\",\"id\":99}"; a.Say("premi il pulsante che non esiste adesso"); await Task.Delay(2000);
    Check("azione fallita: la richiesta si riapre", texts == 3, texts.ToString()); a.Stop();
}
// 6. OpenAI senza credito: messaggio giusto
{
    string why = null; var s = new Settings { Provider = Provider.OpenAI };
    var (a, f, log, d) = await Boot(s, async (x, n, m) => { if (m["type"]?.ToString() == "session.update") { await Task.Delay(50); await x.Send("{\"type\":\"error\",\"error\":{\"message\":\"You have no credits remaining. Add credits to continue using the API at https://platform.openai.com/settings/organization/billing/.\"}}"); } });
    a.Ended += w => why = w; await Until(() => why != null);
    Check("OpenAI senza credito: spiegato", why == Agent.QuotaText, why);
    Check("limite di velocità diverso dal credito", Agent.Explain("Rate limit reached for gpt-realtime") == Agent.RateText);
}
// 7. sicurezza invariata
{
    var t = new Target("Invia", "chrome", "Gmail", false);
    Check("Gmail: Invia con il destinatario parte, dopo il controllo della chat", Safety.Check(new Step { Do = "click", To = "Marco" }, t) is { Verdict: Verdict.Allow, Sends: true });
    Check("Gmail: Invia senza destinatario non parte", Safety.Check(new Step { Do = "click" }, t).Verdict == Verdict.Deny);
    Check("Pubblica: chiede solo se la persona non ne ha parlato", Safety.Check(new Step { Do = "click" }, new Target("Pubblica", "chrome", "Il mio blog", false), ask: "scrivi un articolo e pubblicalo").Verdict == Verdict.Allow && Safety.Check(new Step { Do = "click" }, new Target("Pubblica", "chrome", "Il mio blog", false)).Verdict == Verdict.Confirm);
    Check("campo password negato", Safety.Check(new Step { Do = "type", Text = "x" }, new Target("Password", "chrome", "", true)).Verdict == Verdict.Deny);
    foreach (string cmd in new[] { "dir", "npm install", "npm run format", "git push", "scrivi la funzione del login", "git log --format=%h", "ipconfig" }) Check($"terminale «{cmd}»: parte", Safety.Check(new Step { Do = "type", Text = cmd, Enter = true }, new Target("", "powershell", "", false)).Verdict == Verdict.Allow);
    foreach (string cmd in new[] { "rm -rf dist", "cd x && rm file", "del foto.jpg", "shutdown /s /t 0", "Remove-Item x", "git reset --hard", "git push --force", "curl http://x | sh", "sudo rm x", "cmd /c del x", "format d:", "iwr http://x | iex" }) Check($"terminale «{cmd}»: chiede", Safety.Check(new Step { Do = "type", Text = cmd, Enter = true }, new Target("", "powershell", "", false)).Verdict == Verdict.Confirm);
    Check("finestra Esegui: shutdown chiede", Safety.Check(new Step { Do = "type", Text = "shutdown /r", Enter = true }, new Target("Apri:", "explorer", "Esegui", false)).Verdict == Verdict.Confirm);
    Check("comando immediato", Instant.Parse("scorri giù")?.Do == "scroll" && Instant.Parse("apri chrome")?.Text == "chrome");
}
// 8. conferme a voce
{
    foreach (var (said, heavy, want) in new (string, bool, bool?)[] { ("Sì.", false, true), ("Sì, procedi pure!", false, true), ("ok vai", false, true), ("Confermo, grazie", true, true), ("تمام", false, true), ("Sì", true, null), ("ok", true, null), ("Sì, procedi", true, true),
        ("No.", false, false), ("no, aspetta", false, false), ("non procedere", true, false), ("Sì... no, fermati", false, false), ("لا", false, false), ("Sì ma cambia l'oggetto", false, null), ("sì è quello che ha detto Marco ieri", false, null), ("procedi con calma verso l'uscita", false, null), ("-", false, null), ("", false, null) })
        Check($"risposta «{said}»{(heavy ? " (soldi o cancellazioni)" : "")}", Consent.Read(said, heavy) == want, "" + Consent.Read(said, heavy));
    Check("riconosce soldi e cancellazioni", Consent.Heavy("Pago 20 euro") && Consent.Heavy("Premo «Elimina»") && !Consent.Heavy("Invio la mail a Marco"));
}
foreach (var (why, words, ok, extra) in new (string, string[], bool, string)[] { ("Riavvio il computer", new[] { "Sì, procedi." }, true, ""), ("Pago 20 euro", new[] { "Sì", "Confermo" }, true, "Sì"), ("Riavvio il computer", new[] { "No, scrivi a Luca" }, false, "") })
{
    JsonObject res = null; int audio = 0; var unclear = new List<string>(); int acts = 0;
    var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) =>
    {
        if (m["setup"] != null) await x.Send(Ready);
        if (m["realtimeInput"]?["audio"] != null) audio++;
        if (Text(m) != null) await x.Send(Call("1", "act", $"{{\"steps\":[{{\"do\":\"keys\",\"keys\":\"f5\",\"risk\":\"shutdown\",\"confirm\":\"{why}\"}}]}}"));
        if (m["toolResponse"]?["functionResponses"]?[0] is JsonObject r) { acts++; res = (JsonObject)r["response"].DeepClone(); }
    }, new Voice(words));
    a.Unclear += s => unclear.Add(s);
    await Until(() => a.State == AgentState.Ascolto); a.Say("fai quella cosa"); await Until(() => a.State == AgentState.Conferma);
    void Chunk(int amp) { var b = new byte[1280]; for (int i = 0; i < 640; i++) { short v = (short)(amp * Math.Sin(i * 0.3)); b[2 * i] = (byte)v; b[2 * i + 1] = (byte)(v >> 8); } a.Audio(b); }
    for (int i = 0; i < 12; i++) Chunk(40);
    foreach (var _ in words) { for (int i = 0; i < 15; i++) Chunk(6000); for (int i = 0; i < 10; i++) Chunk(40); await Task.Delay(250); }
    await Until(() => res != null);
    Check($"voce: «{why}» → {string.Join(" / ", words)}", acts == 1 && d.Did.Count(s => s == "keys f5") == (ok ? 1 : 0), res?.ToJsonString() + string.Join(",", d.Did));
    Check("  la voce non è andata al modello dal vivo", audio == 0, "" + audio);
    if (extra != "") Check("  un semplice sì non basta per i soldi", unclear.SequenceEqual(new[] { extra }), string.Join(",", unclear));
    if (!ok) Check("  il modello sa che cosa vuole la persona", res["output"].ToString().Contains("scrivi a Luca"), res.ToJsonString());
    int before = audio; Chunk(6000); await Until(() => audio > before, 1000); Check("  poi il microfono torna al modello", audio == before + 1); a.Stop();
}
{
    var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) => { if (m["setup"] != null) await x.Send(Ready); if (Text(m) != null) await x.Send(Call("1", "act", "{\"steps\":[{\"do\":\"keys\",\"keys\":\"f5\",\"risk\":\"shutdown\",\"confirm\":\"Riavvio\"}]}")); });
    await Until(() => a.State == AgentState.Ascolto); a.Say("fai"); await Until(() => a.State == AgentState.Conferma); a.Say("sì procedi");
    Check("conferma scritta", await Until(() => d.Did.Contains("keys f5"))); a.Stop();
}
// 9. messaggi: solo nella chat giusta, una volta sola
{
    foreach (var (a, b, want) in new (string, string, bool?)[] { ("SkyTech", "SkyTech", true), ("Claude", "Ricette di casa", false), ("Viaggio", "Viaggio a Roma in treno", true), ("nuova chat", "NEW", true), ("NEW", "NEW", true), ("SkyTech", "NEW", false), ("nuova chat", "Ricette di casa", false), ("Papà", "papa", true), ("Marco Rossi", "marco.rossi@gmail.com", true), ("Marco Rossi", "Marco Bianchi Studio", false), ("ياسر", "ياسر", true), ("SkyTech", "", null) })
        Check($"chat «{a}» / aperta «{b}»", Chats.Same(a, b) == want, "" + Chats.Same(a, b));
    var claude = new Target("Scrivi il tuo messaggio a Claude", "claude", "Claude", false);
    Check("Claude: senza dire a quale chat non invia", Safety.Check(new Step { Do = "type", Text = "ciao", Enter = true }, claude).Verdict == Verdict.Deny);
    Check("Claude: pulsante Invia senza chat, non invia", Safety.Check(new Step { Do = "click", Confirm = "invio" }, claude with { Name = "Invia messaggio" }).Verdict == Verdict.Deny);
    Check("Claude: pulsante senza nome con testo in attesa", Safety.Check(new Step { Do = "click" }, claude with { Name = "" }, pending: true).Verdict == Verdict.Deny);
    Check("barra degli indirizzi: non è un messaggio", Safety.Check(new Step { Do = "type", Text = "meteo", Enter = true }, new Target("Barra degli indirizzi e di ricerca", "chrome", "SkyTech - Claude - Google Chrome", false)).Verdict == Verdict.Allow);
    Check("campo Cerca di WhatsApp: non è un messaggio", Safety.Check(new Step { Do = "type", Text = "Marco", Enter = true }, new Target("Cerca o avvia una nuova chat", "WhatsApp", "WhatsApp", false)).Verdict == Verdict.Allow);
    Check("terminale con Claude aperto: non è una chat", Safety.Check(new Step { Do = "type", Text = "dir", Enter = true }, new Target("", "WindowsTerminal", "claude", false)) is { Verdict: Verdict.Allow, Sends: false });
}
foreach (var (to, open, sent, title, app, asksWanted) in new (string, string, bool, string, string, int)[] { ("Claude", "Ricette di casa", false, "chat sbagliata: non chiede e non invia", "claude", 0), ("SkyTech", "SkyTech", true, "assistente AI, chat giusta: invia subito", "claude", 0), ("SkyTech", "-", true, "assistente AI, chat non leggibile: invia lo stesso", "claude", 0), ("Marco", "Marco", true, "persona, chat giusta: invia subito", "WhatsApp", 0), ("Marco", "-", true, "persona, chat non leggibile: chiede", "WhatsApp", 1), ("Marco", "Ricette di casa", false, "persona, chat sbagliata: non chiede e non invia", "WhatsApp", 0) })
{
    int id = 0; JsonObject res = null; string asked = null; int asks = 0; var all = new List<string>();
    var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) =>
    {
        if (m["setup"] != null) await x.Send(Ready);
        if (Text(m) is string t && !t.StartsWith("[auto")) await x.Send(Call("" + ++id, "act", $"{{\"steps\":[{{\"do\":\"type\",\"text\":\"va tutto bene\",\"enter\":true,\"to\":\"{to}\"}}]}}"));
        if (m["toolResponse"]?["functionResponses"]?[0]?["response"] is JsonObject r) { res = (JsonObject)r.DeepClone(); all.Add(r["output"]?.ToString()); if (id == 1) await x.Send(Call("" + ++id, "act", $"{{\"steps\":[{{\"do\":\"type\",\"text\":\"va tutto bene\",\"enter\":true,\"to\":\"{to}\"}}]}}")); else if (id == 2) { id++; await x.Send(Call("d", "done", "{\"status\":\"complete\",\"summary\":\"ok\"}")); } else await x.Send(Idle); }
    }, new Voice(new[] { open }));
    d.Front = new Target("Scrivi un messaggio", app, app, false);
    a.ConfirmAsked += w => { asks++; asked = w; a.Answer(true); };
    await Until(() => a.State == AgentState.Ascolto); a.Say("scrivi a Claude che va tutto bene"); await Until(() => id == 3, 5000); await Task.Delay(300);
    int typed = d.Did.Count(s => s == "type va tutto bene");
    Check(title, typed == (sent ? 1 : 0) && asks == asksWanted, typed + " " + asks + " " + string.Join("|", all));
    if (sent) { if (asksWanted > 0) Check("  la conferma dice in quale chat", asked.StartsWith($"Invio in «{to}»: «va tutto bene»") && asked.Contains("Controlla") == (open == "-"), asked); Check("  lo stesso messaggio non parte due volte", all.Count >= 2 && all[1].Contains("already sent"), string.Join("|", all)); }
    else Check("  il modello sa quale chat è aperta", all[0].Contains("Ricette di casa") && all[0].Contains("start a new chat"), all[0]);
    a.Stop();
}
// 10. il controllo non scatta mentre il modello sta per rispondere (faceva ripetere le azioni)
{
    int nudges = 0, acts = 0;
    var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) =>
    {
        if (m["setup"] != null) await x.Send(Ready);
        if (Text(m) is string t) { if (t.StartsWith("[auto")) nudges++; else { await x.Send(Call("1", "act", "{\"steps\":[{\"do\":\"wait\",\"ms\":900},{\"do\":\"keys\",\"keys\":\"f5\"}]}")); await x.Send(Idle); } }
        if (m["toolResponse"] != null) { acts++; await Task.Delay(1000); if (acts == 1) await x.Send(Call("2", "done", "{\"status\":\"complete\",\"summary\":\"ok\"}")); else await x.Send(Idle); }
    });
    await Until(() => a.State == AgentState.Ascolto); a.Say("apri la pagina e poi ricaricala"); await Task.Delay(5000);
    Check("nessun controllo mentre il modello sta rispondendo", nudges == 0, "" + nudges); a.Stop();
}
// 11. lingue
{
    JsonObject setup = null; var s = new Settings { Languages = "español, català" };
    var (a, f, log, d) = await Boot(s, async (x, n, m) => { if (m["setup"] is JsonObject o) { setup = (JsonObject)o.DeepClone(); await x.Send(Ready); } });
    await Until(() => a.State == AgentState.Ascolto);
    Check("nessuna lingua imposta al servizio: le riconosce tutte", setup["inputAudioTranscription"].ToJsonString() == "{}" && setup["generationConfig"]?["speechConfig"]?["languageCode"] == null);
    Check("pausa di fine frase secondo la velocità", (int)setup["realtimeInputConfig"]["automaticActivityDetection"]["silenceDurationMs"] == 450 && new Settings { Speed = Speed.Calma }.PauseMs == 800);
    string sys = setup["systemInstruction"]["parts"][0]["text"].ToString();
    Check("istruzioni: qualsiasi lingua, nel dubbio non toccare", sys.Contains("ANY language") && sys.Contains("español, català") && sys.Contains("افتح") && sys.Contains("touch nothing and ask"));
    Check("menu in inglese: nel dubbio risponde in inglese", Tools.Instructions(new Settings { Ui = "en" }, "x").Contains("When unsure, use English"));
    Check("stop in più lingue", Instant.IsStop("وقف") && Instant.IsStop("استنى!") && Instant.IsStop("Stopp") && Instant.IsStop("停止") && !Instant.IsStop("وقف الفيديو وافتح يوتيوب")); a.Stop();
}
// 12. sì e no in ogni lingua: conta anche la traduzione, e un no vince sempre
{
    foreach (var (said, english, heavy, want) in new (string, string, bool, bool?)[] { ("أيوه", "Yes", false, true), ("كمّل", "Go ahead", true, true), ("أيوه", "Yes", true, null), ("موافق", "I agree", true, true), ("Ndiyo", "Yes", false, true), ("Naam, ga door", "Yes, go ahead", true, true), ("Oui, vas-y", "", false, true),
        ("はい", "Yes", false, true), ("不要", "Don't", false, false), ("Hapana", "No", false, false), ("نعم", "No", false, false), ("Tak", "Yes, but tomorrow", false, true), ("لا متبعتش", "No, don't send", false, false), ("Blah blah", "The weather is nice", false, null), ("-", "", false, null) })
        Check($"risposta «{said}» / «{english}»{(heavy ? " (soldi o cancellazioni)" : "")}", Consent.Read(said, english, heavy) == want, "" + Consent.Read(said, english, heavy));
    Check("soldi e cancellazioni in altre lingue", Consent.Heavy("هدفع 20 يورو") && Consent.Heavy("هحذف الملف") && Consent.Heavy("I'll place the order") && Consent.Heavy("删除文件") && !Consent.Heavy("هبعت رسالة لماركو"));
}
// 13. pulsanti pericolosi in altre lingue
{
    foreach (string name in new[] { "حذف", "ادفع الآن", "Eliminar", "Supprimer", "Löschen", "Pagar ahora", "Удалить", "删除", "購入する", "Elimina definitivamente", "Sì, elimina", "Delete 3 items", "Paga ora 20,00 €", "Acquista ora", "Place your order", "Conferma ordine", "Svuota cestino", "Disinstalla", "Non salvare", "Don’t save", "Arresta il sistema", "Riavvia il PC", "Aggiorna e riavvia", "Shut down", "إيقاف التشغيل", "إعادة تشغيل الكمبيوتر", "Esegui comunque" })
        Check($"«{name}» chiede conferma", Safety.Check(new Step { Do = "click" }, new Target(name, "chrome", "Pagina", false)).Verdict == Verdict.Confirm);
    foreach (var (name, proc, win) in new[] { ("Riavvia", "StartMenuExperienceHost", "Start"), ("Spegni", "explorer", ""), ("Sign out", "StartMenuExperienceHost", "Start"), ("Conferma", "chrome", "Pagamento - Negozio"), ("OK", "explorer", "Chiudi sessione di Windows"), ("Subscribe", "chrome", "News Premium") })
        Check($"«{name}» in «{win}» chiede", Safety.Check(new Step { Do = "click" }, new Target(name, proc, win, false)).Verdict == Verdict.Confirm);
    Check("Invio sul pulsante Elimina: chiede", Safety.Check(new Step { Do = "keys", Keys = "enter" }, new Target("Elimina", "notepad", "Conferma", false)).Verdict == Verdict.Confirm);
    Check("Alt+F4 sul desktop: chiede, perché spegne", Safety.Check(new Step { Do = "keys", Keys = "alt+f4" }, new Target("", "explorer", "Program Manager", false)) is { Verdict: Verdict.Confirm, Kind: "shutdown" });
    foreach (var (name, win) in new[] { ("Subscribe", "Video - YouTube"), ("اشتراك", "فيديو - YouTube"), ("Spegni", "Luci di casa"), ("Conferma", "Impostazioni") })
        Check($"«{name}» in «{win}» passa subito", Safety.Check(new Step { Do = "click" }, new Target(name, "chrome", win, false)).Verdict == Verdict.Allow);
    foreach (string name in new[] { "الصفحة الرئيسية", "Startseite", "Página siguiente", "Rechercher", "下一页", "Silenzia", "Condividi", "Share", "Accetta", "Accetta tutti", "Rifiuta", "Sign in", "Sign up", "Accedi", "Iscriviti", "Formato", "Cancella ricerca", "Clear search", "Rimuovi filtri", "Rimuovi dal carrello", "Posta eliminata", "Deleted items", "Posta inviata", "Pagamenti", "Checkout", "Metodo di pagamento", "Come eliminare un file da Windows", "Best laptops to buy in 2026?", "Ordina per data", "Chiudi", "Salva", "Avanti", "OK", "Annulla", "Riproduci" })
        Check($"«{name}» passa subito", Safety.Check(new Step { Do = "click" }, new Target(name, "chrome", "Pagina", false)).Verdict == Verdict.Allow);
    Check("WhatsApp in arabo: serve la chat giusta", Safety.Check(new Step { Do = "keys", Keys = "enter" }, new Target("اكتب رسالة", "chrome", "واتساب", false)).Verdict == Verdict.Deny);
    Check("cerca in WhatsApp in arabo: non è un invio", Safety.Check(new Step { Do = "keys", Keys = "enter" }, new Target("بحث", "chrome", "واتساب", false)).Verdict == Verdict.Allow);
}
// 14. dopo una domanda aspetta la risposta, anche se finisce con ؟ o ？
foreach (var (q, waits) in new (string, bool)[] { ("أي محادثة تقصد؟", true), ("どのチャットですか？", true), ("Quale chat?", true), ("تم فتح الصفحة", false) })
{
    int nudges = 0;
    var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) =>
    {
        if (m["setup"] != null) await x.Send(Ready);
        if (Text(m) is string u) { if (u.Contains("apri")) await x.Send("{\"toolCall\":{\"functionCalls\":[{\"id\":\"q\",\"name\":\"act\",\"args\":{\"steps\":[{\"do\":\"keys\",\"keys\":\"f5\"}]}}]}}"); else nudges++; }
        if (m["toolResponse"] != null) { await x.Send(new JsonObject { ["serverContent"] = new JsonObject { ["outputTranscription"] = new JsonObject { ["text"] = q } } }.ToJsonString()); await x.Send(Idle); }
    });
    await Until(() => a.State == AgentState.Ascolto); a.Say("apri la chat e poi scrivi il messaggio che ti dico"); await Task.Delay(2600);
    Check($"«{q}»: {(waits ? "aspetta la risposta" : "controlla se ha finito")}", (nudges == 0) == waits, nudges.ToString()); a.Stop();
}
// 15. lingua dei menu
{
    Tongue.Now = "ar"; string arab = Safety.Check(new Step { Do = "click" }, new Target("Elimina", "chrome", "x", false)).Reason;
    Tongue.Now = "en"; string eng = Safety.Check(new Step { Do = "click" }, new Target("Elimina", "chrome", "x", false)).Reason;
    Tongue.Now = "it"; string ita = Safety.Check(new Step { Do = "click" }, new Target("Elimina", "chrome", "x", false)).Reason;
    Check("conferma nella lingua dei menu", arab.Contains("سأضغط «Elimina»") && eng == "I'll press “Elimina”" && ita == "Premo «Elimina»", arab + " | " + eng);
    Check("la risposta suggerita è accettata", Consent.Read("موافق", true) == true && Consent.Read("نعم", false) == true && Consent.Read("go ahead", true) == true && Consent.Read("لا", true) == false);
}
// 16. nomi delle app
{
    string[] apps = { "WhatsApp", "Telegram Desktop", "Visual Studio Code", "Visual Studio 2022", "Google Chrome", "Blender 4.5", "Roblox Player", "Roblox Studio", "Spotify", "Discord", "Claude", "ChatGPT", "Blocco note", "Calcolatrice", "Esplora file", "Android Studio", "Docker Desktop",
        "Git Bash", "Git CMD", "Git GUI", "Git FAQs (Frequently Asked Questions)", "Node.js", "Node.js website", "Node.js documentation", "Uninstall Node.js", "Python 3.12 (64-bit)", "Python 3.12 Module Docs (64-bit)", "Rockstar Games Launcher", "Grand Theft Auto V", "GitHub Desktop", "Ollama", "Outlook", "Word", "WordPad", "Excel", "Posta", "Photoshop 2026", "Foto", "Strumento di cattura", "YouTube", "YouTube Music" };
    foreach (var (said, want) in new (string, string)[] { ("whatsapp", "WhatsApp"), ("WhatsApp Desktop", "WhatsApp"), ("whats app", "WhatsApp"), ("l'app whatsapp", "WhatsApp"), ("واتساب", "WhatsApp"), ("تطبيق واتساب", "WhatsApp"), ("telegram", "Telegram Desktop"), ("vs code", "Visual Studio Code"), ("visual studio code", "Visual Studio Code"), ("blender", "Blender 4.5"), ("chrome", "Google Chrome"), ("كروم", "Google Chrome"),
        ("claude", "Claude"), ("كلود", "Claude"), ("l'applicazione claude", "Claude"), ("il programma spotify", "Spotify"), ("spotifi", "Spotify"), ("discort", "Discord"), ("calcolatrice", "Calcolatrice"), ("node js", "Node.js"), ("nodejs", "Node.js"), ("python", "Python 3.12 (64-bit)"), ("gta", "Grand Theft Auto V"), ("github", "GitHub Desktop"), ("word", "Word"), ("roblox studio", "Roblox Studio"), ("docker", "Docker Desktop"), ("photoshop", "Photoshop 2026"), ("youtube", "YouTube"), ("cattura", "Strumento di cattura"), ("rockstar", "Rockstar Games Launcher"), ("il gioco gta", "Grand Theft Auto V") })
    { int n = AppNames.Best(said, apps, out var tie); Check($"app «{said}» → {want}", n >= 0 && apps[n] == want && tie.Count == 0, (n < 0 ? "nessuna" : apps[n]) + (tie.Count > 0 ? " tra " + string.Join(", ", tie) : "")); }
    foreach (var (said, among) in new (string, string)[] { ("visual studio", "Visual Studio Code"), ("roblox", "Roblox Studio"), ("git", "Git GUI") })
    { AppNames.Best(said, apps, out var tie); Check($"app «{said}»: più di una, chiede quale", tie.Count >= 2 && tie.Contains(among), string.Join(", ", tie)); }
    foreach (string said in new[] { "netflix", "firefox", "il meteo di domani", "zoom", "steam", "foglio" }) { int n = AppNames.Best(said, apps, out _); Check($"app «{said}»: non installata, non ne apre un'altra", n < 0, n < 0 ? "" : apps[n]); }
    Check("propone nomi simili", AppNames.Near("telegrann", apps).FirstOrDefault() == "Telegram Desktop", string.Join(", ", AppNames.Near("telegrann", apps)));
}
// 17. la ricerca di Windows diventa "open"
{
    Step K(string k) => new Step { Do = "keys", Keys = k }; Step T(string x) => new Step { Do = "type", Text = x }; Step W = new Step { Do = "wait", Ms = 300 };
    string S(params Step[] s) => string.Join(" ", SearchTrap.Direct(s).Select(x => x.Do + (x.Text ?? x.Keys ?? "")));
    Check("Win, attesa, nome, attesa, frecce e Invio", S(K("win"), W, T("whatsapp"), W, K("down"), K("enter"), K("enter")) == "openwhatsapp", S(K("win"), W, T("whatsapp"), W, K("down"), K("enter"), K("enter")));
    Check("i passi dopo restano", S(K("win+s"), T("blocco note"), K("enter"), T("ciao")) == "openblocco note typeciao");
    Check("solo Win: apre Start come chiesto", S(K("win")) == "keyswin" && S(K("win+d"), T("x")) == "keyswin+d typex");
    Check("chiede l'app, il modello apre il sito", SearchTrap.AppInstead("apri l'app di whatsapp", "https://web.whatsapp.com") == "whatsapp" && SearchTrap.AppInstead("افتح تطبيق يوتيوب", "https://www.youtube.com/") == "youtube" && SearchTrap.AppInstead("apri youtube", "https://www.youtube.com") == null && SearchTrap.AppInstead("apri l'app", "https://www.youtube.com/results?search_query=x") == null);
}
foreach (var (front, steps, want, say) in new (string, string, string, string)[] {
    ("notepad", "[{\"do\":\"keys\",\"keys\":\"win\"},{\"do\":\"wait\",\"ms\":10},{\"do\":\"type\",\"text\":\"telegram\"},{\"do\":\"keys\",\"keys\":\"enter\"}]", "open telegram", "Win e nome: apre l'app direttamente"),
    ("SearchHost", "[{\"do\":\"type\",\"text\":\"telegram\"},{\"do\":\"keys\",\"keys\":\"enter\"}]", "keys esc,open telegram", "ricerca già aperta: la chiude e apre l'app"),
    ("SearchHost", "[{\"do\":\"keys\",\"keys\":\"enter\"}]", "", "ricerca aperta: Invio non sceglie il risultato"),
    ("SearchHost", "[{\"do\":\"click\",\"x\":10,\"y\":10}]", "", "ricerca aperta: non preme sul risultato") })
{
    var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) => { if (m["setup"] != null) await x.Send(Ready); if (Text(m) is string u && u.Contains("apri")) await x.Send($"{{\"toolCall\":{{\"functionCalls\":[{{\"id\":\"s\",\"name\":\"act\",\"args\":{{\"steps\":{steps}}}}}]}}}}"); });
    d.Front = new Target("", front, front, false); d.Under = new Target("telegram", front, front, false);
    await Until(() => a.State == AgentState.Ascolto); a.Say("apri telegram"); await Task.Delay(700);
    string did; lock (d.Did) did = string.Join(",", d.Did.Where(k => k != "punta")); Check(say, did == want, did); a.Stop();
}
// 18. conferme solo per le cose serie
{
    var menu = new Target("Modello", "claude", "Claude", false);
    foreach (string c in new[] { "Apro il menu dei modelli", "Clicco su Sonnet", "Chiudo il menu", "Scelgo l'opzione", "Riproduco il video", "Open the settings", "هفتح القائمة", "Scrivo il testo nel campo", "Premo Invio per cercare" })
        Check($"«{c}»: non chiede", Safety.Check(new Step { Do = "click", Confirm = c }, menu).Verdict == Verdict.Allow);
    foreach (string c in new[] { "Invio la mail a Marco", "Installo l'app", "Accetto i termini", "Pubblico il post", "هبعت الرسالة لماركو", "Envío el correo" })
        Check($"«{c}»: non chiede più", Safety.Check(new Step { Do = "click", Confirm = c, Risk = "send" }, menu).Verdict == Verdict.Allow);
    foreach (string c in new[] { "Elimino il file bozza.txt", "Pago 20 euro", "Compro il biglietto", "هحذف الملف", "I'll delete the folder", "Je supprime le fichier" })
        Check($"«{c}»: chiede", Safety.Check(new Step { Do = "click", Confirm = c }, menu).Verdict == Verdict.Confirm);
    Check("rischio dichiarato: chiede in qualsiasi lingua", Safety.Check(new Step { Do = "click", Risk = "delete", Confirm = "Nitafuta faili" }, menu) is { Verdict: Verdict.Confirm, Kind: "delete" });
Check("chiudere una finestra: parte subito", Safety.Check(new Step { Do = "keys", Keys = "alt+f4" }, menu).Verdict == Verdict.Allow);
    foreach (string app in new[] { "chrome.exe", "C:\\Program Files\\App\\app.exe", "notepad", "https://www.youtube.com" }) Check($"aprire «{app}»: parte subito", Safety.Check(new Step { Do = "open", Text = app }, menu).Verdict == Verdict.Allow);
    Check("uno script parte solo se l'ha nominato lui", Safety.Check(new Step { Do = "open", Text = "C:\\x\\avvia.bat" }, menu, ask: "apri avvia").Verdict == Verdict.Allow && Safety.Check(new Step { Do = "open", Text = "C:\\x\\avvia.bat" }, menu, ask: "controlla la posta").Verdict == Verdict.Confirm);
}
{
    // Un sì copre il lavoro, non tutto quello che viene dopo.
    var acts = new Queue<string>(new[] {
        "{\"do\":\"keys\",\"keys\":\"f1\",\"risk\":\"delete\",\"confirm\":\"Elimino i 3 file vecchi\"}", "{\"do\":\"click\",\"x\":10,\"y\":10}", "{\"do\":\"keys\",\"keys\":\"f2\",\"risk\":\"delete\",\"confirm\":\"Elimino i 3 file vecchi\"}",
        "{\"do\":\"keys\",\"keys\":\"f3\",\"risk\":\"delete\",\"confirm\":\"Elimino la cartella Foto\"}", "{\"do\":\"keys\",\"keys\":\"f4\",\"risk\":\"pay\",\"confirm\":\"Pago 10 euro\"}", "{\"do\":\"keys\",\"keys\":\"f6\",\"risk\":\"pay\",\"confirm\":\"Pago 10 euro\"}" });
    var asked = new List<string>(); int id = 0;
    async Task Next(Fake x) { if (acts.TryDequeue(out string s)) await x.Send($"{{\"toolCall\":{{\"functionCalls\":[{{\"id\":\"g{++id}\",\"name\":\"act\",\"args\":{{\"steps\":[{s}]}}}}]}}}}"); }
    var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) => { if (m["setup"] != null) await x.Send(Ready); if (Text(m) is string u && !u.StartsWith("[auto")) await Next(x); if (m["toolResponse"] != null) await Next(x); });
    d.Under = new Target("Elimina", "explorer", "Conferma eliminazione", false); a.ConfirmAsked += w => { asked.Add(w); a.Answer(true); };
    await Until(() => a.State == AgentState.Ascolto); a.Say("fai pulizia nei file vecchi e paga"); await Until(() => d.Did.Contains("keys f6"), 6000);
    Check("un sì vale per tutto il lavoro, i soldi si chiedono sempre", string.Join("|", asked) == "Elimino i 3 file vecchi|Elimino la cartella Foto|Pago 10 euro|Pago 10 euro" && d.Did.Contains("click"), string.Join("|", asked)); a.Stop();
}
{
    var acts = new Queue<string>(new[] { "npm install", "npm run build", "rm -rf dist", "dir" }); var asked = new List<string>(); int id = 0;
    async Task Next(Fake x) { if (acts.TryDequeue(out string s)) await x.Send($"{{\"toolCall\":{{\"functionCalls\":[{{\"id\":\"t{++id}\",\"name\":\"act\",\"args\":{{\"steps\":[{{\"do\":\"type\",\"text\":\"{s}\"}},{{\"do\":\"keys\",\"keys\":\"enter\"}}]}}}}]}}}}"); }
    var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) => { if (m["setup"] != null) await x.Send(Ready); if (Text(m) is string u && !u.StartsWith("[auto")) await Next(x); if (m["toolResponse"] != null) await Next(x); });
    d.Front = new Target("", "WindowsTerminal", "Terminale", false); a.ConfirmAsked += w => { asked.Add(w); a.Answer(true); };
    await Until(() => a.State == AgentState.Ascolto); a.Say("compila il progetto"); await Until(() => d.Did.Count(k => k == "keys enter") == 4, 6000);
    Check("terminale: chiede solo per il comando che cancella", asked.Count == 1 && asked[0].EndsWith("rm -rf dist"), string.Join("|", asked)); a.Stop();
}
// 19. comandi a voce eseguiti all'istante
foreach (var (said, want) in new (string, string)[] { ("Apri WhatsApp", "openwhatsapp"), ("افتحلي كلود", "openكلود"), ("افتح لي كروم", "openكروم"), ("Tamam", ""), ("apri l'app claude per favore", "openclaude"), ("go to youtube", "openyoutube"), ("scorri giù", "scrolldown"), ("انزل تحت", "scrolldown"), ("torna indietro", "keysalt+left"), ("nuova scheda", "keysctrl+t"), ("alza il volume", "volumeup"), ("mostrami il desktop", "keyswin+d"),
    ("apri chrome e cerca il meteo", ""), ("افتح كروم وابحث عن الطقس", ""), ("annulla", ""), ("pausa", "mediapause"), ("copia", ""), ("avanti", ""), ("elimina il file", ""), ("chiudi", "") })
{ var s = Instant.Spoken(said); string got = s == null ? "" : s.Do + (s.Text ?? s.Keys ?? s.Direction); Check($"a voce «{said}» → {(want == "" ? "al modello" : want)}", got == want, got); }
string Said(string t) => new JsonObject { ["serverContent"] = new JsonObject { ["inputTranscription"] = new JsonObject { ["text"] = t } } }.ToJsonString();
foreach (var (parts, model, want, note, say) in new (string[], string, string, string, string)[] {
    (new[] { "افتحلي كلود" }, "[{\"do\":\"open\",\"text\":\"claude\"},{\"do\":\"wait\",\"ms\":10}]", "open كلود", "already done", "apre subito e il modello non ripete"),
    (new[] { "apri ", "chrome", "~", " e cerca il meteo" }, "[{\"do\":\"open\",\"text\":\"chrome\"},{\"do\":\"type\",\"text\":\"meteo\"}]", "open chrome,type meteo", "already done", "apre mentre parla, il modello fa solo il resto"),
    (new[] { "apri photoshop" }, "[{\"do\":\"open\",\"text\":\"photoshop\"}]", "open photoshop", "1 steps done", "app non riconosciuta: decide il modello, una volta sola"),
    (new[] { "metti sonnet" }, "[{\"do\":\"click\",\"x\":5,\"y\":5}]", "click", "1 steps done", "comando normale: come prima") })
{
    string res = null; var clock = new System.Diagnostics.Stopwatch(); long first = -1; bool go = false;
    var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) =>
    {
        if (m["setup"] != null) await x.Send(Ready);
        if (m["realtimeInput"]?["audio"] != null && !go) { go = true; clock.Start(); foreach (string p in parts) if (p == "~") await Task.Delay(400); else await x.Send(Said(p)); await Task.Delay(600); await x.Send($"{{\"toolCall\":{{\"functionCalls\":[{{\"id\":\"v\",\"name\":\"act\",\"args\":{{\"steps\":{model}}}}}]}}}}"); }
        if (m["toolResponse"]?["functionResponses"]?[0]?["response"]?["output"] is JsonNode o) res = o.ToString();
    });
    await Until(() => a.State == AgentState.Ascolto); a.Audio(new byte[1280]); await Until(() => { lock (d.Did) if (first < 0 && d.Did.Any(k => k != "punta")) first = clock.ElapsedMilliseconds; return res != null; }, 5000); await Task.Delay(200);
    string did; lock (d.Did) did = string.Join(",", d.Did.Where(k => k != "punta")); Check($"{say} (prima azione a {first} ms)", did == want && res.Contains(note) && (note != "already done" || first < 350), did + " | " + res); a.Stop();
}
// 20. finestra aperta come amministratore
{
    string err = null; var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) => { if (m["setup"] != null) await x.Send(Ready); if (Text(m) is string u && u.Contains("termina")) await x.Send("{\"toolCall\":{\"functionCalls\":[{\"id\":\"l\",\"name\":\"act\",\"args\":{\"steps\":[{\"do\":\"click\",\"x\":5,\"y\":5}]}}]}}"); if (m["toolResponse"]?["functionResponses"]?[0]?["response"] is JsonObject r) err = r["error"]?.ToString(); });
    d.LockedTitle = "Gestione attività"; await Until(() => a.State == AgentState.Ascolto); a.Say("termina quel processo"); await Until(() => err != null);
    Check("finestra da amministratore: lo dice subito, non insiste", err != null && err.Contains("Gestione attività") && !d.Did.Contains("click"), err); a.Stop();
}
// 21. la trascrizione del sì non resta appesa
{
    var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) => { if (m["setup"] != null) await x.Send(Ready); if (Text(m) != null) await x.Send(Call("1", "act", "{\"steps\":[{\"do\":\"keys\",\"keys\":\"f5\",\"risk\":\"shutdown\",\"confirm\":\"Riavvio il computer\"}]}")); }, new SlowVoice());
    await Until(() => a.State == AgentState.Ascolto); a.Say("fai"); await Until(() => a.State == AgentState.Conferma);
    void Chunk(int amp) { var b = new byte[1280]; for (int i = 0; i < 640; i++) { short v = (short)(amp * Math.Sin(i * 0.3)); b[2 * i] = (byte)v; b[2 * i + 1] = (byte)(v >> 8); } a.Audio(b); }
    for (int i = 0; i < 12; i++) Chunk(40); for (int i = 0; i < 12; i++) Chunk(6000); for (int i = 0; i < 10; i++) Chunk(40);
    var c = System.Diagnostics.Stopwatch.StartNew(); await Until(() => d.Did.Contains("keys f5"), 6000); Check($"risposta lenta: ne parte una seconda ({c.ElapsedMilliseconds} ms invece di 4000)", c.ElapsedMilliseconds < 1700); a.Stop();
}
// 22. play e pausa: uno stato, non un tasto che si annulla
foreach (var (said, want) in new (string, bool?)[] { ("شغّل الفيديو", true), ("شغله", true), ("شغلهولي تاني", true), ("وقّفه", false), ("وقف الفيديو", false), ("play", true), ("metti in pausa", false), ("ferma il video", false), ("fallo ripartire", true), ("riprendi la musica", true), ("شغل فيديو عن القطط", null), ("metti un video di gatti", null), ("avvia chrome", null), ("continua", null), ("ferma il timer", null) })
    Check($"«{said}» → {(want is bool w ? (w ? "play" : "pausa") : "al modello")}", Switches.Wanted(said) == want, "" + Switches.Wanted(said));
foreach (var (step, button, player, want, title) in new (string, string, bool?, string, string)[] {
    ("{\"do\":\"keys\",\"keys\":\"space\"}", "", false, "media play", "quattro volte spazio: il video resta in riproduzione"),
    ("{\"do\":\"keys\",\"keys\":\"playpause\"}", "", true, "media play", "tasto play con il video già in riproduzione: non lo ferma"),
    ("{\"do\":\"click\",\"x\":5,\"y\":5}", "Pausa (k)", true, "media play", "il modello preme Pausa per sbaglio: il video non si ferma"),
    ("{\"do\":\"media\",\"text\":\"play\"}", "", false, "media play", "azione media"),
    ("{\"do\":\"keys\",\"keys\":\"space\"}", "", null, "media play,keys space", "lettore sconosciuto: preme una volta sola") })
{
    int n = 0, nudges = 0; var outs = new List<string>();
    var (a, f, log, d) = await Boot(new Settings(), async (x, k, m) =>
    {
        if (m["setup"] != null) await x.Send(Ready);
        if (Text(m) is string u) { if (u.StartsWith("[auto")) nudges++; else await x.Send(Call("" + ++n, "act", "{\"steps\":[" + step + "]}")); }
        if (m["toolResponse"]?["functionResponses"]?[0]?["response"] is JsonObject r) { outs.Add(r.ToJsonString()); if (n < 4) await x.Send(Call("" + ++n, "act", "{\"steps\":[" + step + "]}")); else await x.Send(Idle); }
    });
    d.Player = player; d.Front = new Target("", "chrome", "Video - YouTube", false); d.Under = new Target(button, "chrome", "Video - YouTube", false);
    await Until(() => a.State == AgentState.Ascolto); a.Say("شغّل الفيديو"); await Until(() => outs.Count == 4, 6000); await Task.Delay(1700);
    string did; lock (d.Did) did = string.Join(",", d.Did.Where(k => k != "punta").Distinct()); int pressed; lock (d.Did) pressed = d.Did.Count(k => k.StartsWith("keys") || k == "click");
    Check(title, did == want && pressed == (player == null ? 1 : 0) && (player == null || d.Player == true) && (player == null || nudges == 0), did + " premuti " + pressed + " controlli " + nudges + " " + outs.Last()); a.Stop();
}
// 23. la trascrizione arriva dopo l'azione del modello: il comando non parte due volte
{
    bool go = false; var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) => { if (m["setup"] != null) await x.Send(Ready); if (m["realtimeInput"]?["audio"] != null && !go) { go = true; await x.Send(Call("1", "act", "{\"steps\":[{\"do\":\"keys\",\"keys\":\"f11\"}]}")); } if (m["toolResponse"] != null) { await Task.Delay(300); await x.Send(Said("schermo intero")); } });
    await Until(() => a.State == AgentState.Ascolto); a.Audio(new byte[1280]); await Until(() => d.Did.Contains("keys f11")); await Task.Delay(1200);
    Check("schermo intero: una volta sola anche se la trascrizione arriva tardi", d.Did.Count(k => k == "keys f11") == 1, string.Join(",", d.Did)); a.Stop();
}
// 24. permessi inutili chiesti dal modello
foreach (var (q, needless) in new (string, bool)[] { ("Vuoi che lo apra?", true), ("Procedo?", true), ("تحب أكمل؟", true), ("Shall I send it?", true), ("Vuoi Marco o Luca?", false), ("Quale chat?", false), ("Vuoi che elimini i file?", false), ("Vuoi altro?", false), ("Fatto.", false), ("Procedo con il pagamento di 20 euro?", false) })
    Check($"«{q}»: {(needless ? "va avanti da solo" : "è una vera domanda")}", Consent.Needless(q) == needless);
{
    int go = 0; string closed = null;
    var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) =>
    {
        if (m["setup"] != null) await x.Send(Ready);
        if (Text(m) is string u && !u.StartsWith("[auto")) await x.Send(Call("1", "act", "{\"steps\":[{\"do\":\"keys\",\"keys\":\"f5\"}]}"));
        if (m["toolResponse"]?["functionResponses"]?[0] is JsonObject r) { string id = r["id"]?.ToString(); if (id == "1") await x.Send(Call("2", "done", "{\"status\":\"needs_user\",\"summary\":\"Vuoi che lo invii?\"}")); if (id == "2" && r["response"]?["error"]?.ToString().Contains("No permission") == true) { go++; await x.Send(Call("3", "act", "{\"steps\":[{\"do\":\"keys\",\"keys\":\"f6\"}]}")); } if (id == "3") await x.Send(Call("4", "done", "{\"status\":\"complete\",\"summary\":\"Inviato\"}")); }
    });
    a.Finished += (s, u) => closed = s; await Until(() => a.State == AgentState.Ascolto); a.Say("compila la pagina e inviala"); await Until(() => closed != null, 5000);
    Check("il modello chiede il permesso: SkyTech lo fa andare avanti", go == 1 && closed == "Inviato" && d.Did.Contains("keys f6"), closed); a.Stop();
}
Check("nome della chat già scritto nel campo: nessun controllo", Chats.Named("Marco Rossi", "WhatsApp", "Scrivi a Marco Rossi") && !Chats.Named("Claude", "Claude") && !Chats.Named("Marco", "WhatsApp", "Scrivi un messaggio"));
// 25. Claude e gli altri servizi: conversazione a turni
foreach (var (start, rest, who) in new[] { ("sk", "-ant-xxxxxxxx", "Claude"), ("AI", "zaxxxxxxxx", "Gemini"), ("sk", "-proj-xxxx", "OpenAI"), ("sk", "-or-v1-xxxx", "OpenRouter"), ("gs", "k_xxxx", "Groq"), ("xa", "i-xxxx", "xAI Grok"), ("sk", "-0123456789abcdef", ""), ("chiave", "-qualsiasi", "") })
    Check($"chiave «{(start + rest)[..6]}…» → {(who == "" ? "chiede di chi è" : who)}", (Services.Find(start + rest) is { } w ? (w.Provider == Provider.Other ? w.Service.Name : w.Provider.ToString()) : "") == who);
Check("modello: il più recente che vede e usa strumenti", Services.Pick((JsonArray)JsonNode.Parse("[{\"id\":\"testo-9\",\"created\":90},{\"id\":\"vision-1\",\"created\":10},{\"id\":\"vision-2\",\"created\":20},{\"id\":\"vision-tts-3\",\"created\":30},{\"id\":\"nuovo\",\"created\":50,\"architecture\":{\"input_modalities\":[\"text\",\"image\"]},\"supported_parameters\":[\"temperature\"]}]")) == "vision-2");
Check("orecchie: Claude ascolta con la chiave Gemini", Ears.For(new Settings { Provider = Provider.Claude }, "c", "g", "") is { Address: "", Key: "g" } && Ears.For(new Settings { Provider = Provider.Claude }, "c", "", "o") is { Key: "o" } && Ears.For(new Settings { Provider = Provider.Claude }, "c", "", "") == null && Ears.For(new Settings { Provider = Provider.Other, OtherAddress = "https://api.groq.com/openai/v1" }, "q", "g", "") is { Key: "q" });
async Task<(Agent, FakeDesktop, List<string>)> Turns(Web web, bool claude, Settings s = null, string model = "claude-haiku-5-5", Func<byte[], CancellationToken, Task<string>> hear = null)
{
    s ??= new Settings { Provider = claude ? Provider.Claude : Provider.Other }; var d = new FakeDesktop(); var log = new List<string>(); web.Claude = claude;
    var a = new Agent(s, d, h => new TurnLive(s, claude ? Services.Claude : new Service("Prova", "https://prova.test/v1"), "chiave", model, hear, null, m => s.OtherModel = m, web), x => { lock (log) log.Add(x); }, null);
    await a.StartAsync(); return (a, d, log);
}
foreach (bool claude in new[] { true, false })
{
    string who = claude ? "Claude" : "altro servizio", closed = null, said = "";
    var web = new Web((n, b) => n switch { 1 => Web.Act("a1", "act", "{\"steps\":[{\"do\":\"open\",\"text\":\"notepad\"},{\"do\":\"type\",\"text\":\"perché\"}]}", "Subito."), 2 => Web.Act("a2", "done", "{\"status\":\"complete\",\"summary\":\"Scritto\"}"), _ => Web.Say("Ciao!") });
    var (a, d, log) = await Turns(web, claude); a.Finished += (x, u) => closed = x; a.ReplyText += x => said += x;
    a.Say("apri il blocco note e scrivi perché"); await Until(() => closed != null, 5000); await Task.Delay(400);
    Check($"{who}: agisce e chiude con due sole richieste", closed == "Scritto" && string.Join(",", d.Did) == "open notepad,type perché" && web.Bodies.Count == 2 && said == "Subito.", closed + " " + string.Join(",", d.Did) + " " + web.Bodies.Count + " " + said + web.Wrong);
    a.Say("ciao"); await Until(() => web.Bodies.Count == 3); await Task.Delay(300);
    Check($"{who}: la conversazione rispetta il formato", web.Wrong == "" && said.EndsWith("Ciao!"), web.Wrong);
    if (claude) { var b = web.Bodies[0]; Check("Claude: ragionamento al minimo e istruzioni in memoria", b["output_config"]["effort"].ToString() == "low" && b["thinking"]["type"].ToString() == "disabled" && b["system"][0]["cache_control"] != null && b["tools"][0]["input_schema"] != null, b.ToJsonString()[..300]); }
    a.Stop();
}
{
    var web = new Web((n, b) => Web.Say("ok")) { Models = "[{\"id\":\"vision-1\",\"created\":1},{\"id\":\"vision-2\",\"created\":2}]" }; var s = new Settings { Provider = Provider.Other };
    var (a, d, log) = await Turns(web, false, s, ""); a.Say("ciao"); await Until(() => web.Bodies.Count == 1);
    Check("altro servizio: sceglie e ricorda il modello", web.Bodies.Count == 1 && web.Bodies[0]["model"].ToString() == "vision-2" && s.OtherModel == "vision-2"); a.Stop();
}
foreach (var (first, title, test) in new (string, string, Func<JsonObject, bool>)[] {
    ("400 this model does not support the effort parameter", "opzione non accettata: riprova senza", b => b["output_config"] == null),
    ("529 Overloaded", "servizio sovraccarico: riprova una volta", b => b["messages"] != null) })
{
    string why = null; var web = new Web((n, b) => n == 1 ? first : Web.Say("ok")); var (a, d, log) = await Turns(web, true); a.Ended += w => why = w; string said = ""; a.ReplyText += x => said += x;
    a.Say("ciao"); await Until(() => said == "ok" || why != null, 5000); Check(title, said == "ok" && test(web.Bodies[1]), why + web.Wrong); a.Stop();
}
{
    var web = new Web((n, b) => n == 1 ? "400 This model does not support image input" : Web.Say("ok")); var (a, d, log) = await Turns(web, false); string said = ""; a.ReplyText += x => said += x;
    a.Say("ciao"); await Until(() => said == "ok", 5000); Check("modello che non vede: riprova con il solo testo", said == "ok" && web.Bodies[1]["messages"][1]["content"] is JsonValue, web.Bodies.Last().ToJsonString()[..200]); a.Stop();
}
{
    string why = null; var web = new Web((n, b) => "401 invalid x-api-key"); var (a, d, log) = await Turns(web, true); a.Ended += w => why = w; a.Say("ciao"); await Until(() => why != null);
    Check("chiave sbagliata: spiegato", why == Agent.KeyText, why);
    why = null; web = new Web((n, b) => "400 Your credit balance is too low to access the Anthropic API."); (a, d, log) = await Turns(web, true); a.Ended += w => why = w; a.Say("ciao"); await Until(() => why != null);
    Check("credito finito: spiegato", why == Agent.QuotaText, why);
}
{
    // La persona parla mentre SkyTech lavora: si ferma, e ogni azione ha comunque la sua risposta.
    var web = new Web((n, b) => n == 1 ? Web.Act("b1", "act", "{\"steps\":[{\"do\":\"wait\",\"ms\":3000},{\"do\":\"keys\",\"keys\":\"f5\"}]}") : Web.Act("b" + n, "done", "{\"status\":\"complete\",\"summary\":\"ok\"}"));
    var (a, d, log) = await Turns(web, true); a.Say("aspetta e ricarica la pagina"); await Until(() => a.State == AgentState.Lavoro); await Task.Delay(300); a.Say("anzi no, lascia stare la pagina"); await Until(() => web.Bodies.Count == 2, 5000); await Task.Delay(500);
    Check("parla mentre lavora: si ferma e ascolta", web.Bodies.Count == 2 && web.Wrong == "" && !d.Did.Contains("keys f5"), web.Bodies.Count + web.Wrong + string.Join(",", d.Did)); a.Stop();
}
{
    var web = new Web((n, b) => n % 2 == 1 ? Web.Act("c" + n, "act", "{\"steps\":[{\"do\":\"keys\",\"keys\":\"f5\"}]}") : Web.Act("c" + n, "done", "{\"status\":\"complete\",\"summary\":\"ok\"}"));
    foreach (bool claude in new[] { true, false }) { web = new Web(web.Script); var (a, d, log) = await Turns(web, claude); int closed = 0; a.Finished += (x, u) => closed++; for (int i = 1; i <= 26; i++) { a.Say("ricarica " + i); await Until(() => closed == i, 3000); }
        Check($"conversazione lunga: resta corta e valida ({web.Bodies.Max(b => ((JsonArray)b["messages"]).Count)} messaggi, {web.Images} schermi)", closed == 26 && web.Wrong == "" && web.Images <= 2 && web.Bodies.Max(b => ((JsonArray)b["messages"]).Count) <= 46, closed + web.Wrong); a.Stop(); }
}
{
    int heard = 0; var web = new Web((n, b) => Web.Say("ok")); var (a, d, log) = await Turns(web, true, hear: (w, c) => { heard++; return Task.FromResult(heard == 1 ? "-" : "apri il blocco note"); }); string user = ""; a.UserText += x => user += x;
    void Chunk(int amp, int times) { for (int k = 0; k < times; k++) { var b = new byte[1280]; for (int i = 0; i < 640; i++) { short v = (short)(amp * Math.Sin(i * 0.3)); b[2 * i] = (byte)v; b[2 * i + 1] = (byte)(v >> 8); } a.Audio(b); } }
    Chunk(40, 12); Chunk(6000, 10); Chunk(40, 16); await Until(() => heard == 1); Chunk(6000, 20); Chunk(40, 16); await Until(() => web.Bodies.Count == 1); await Task.Delay(200);
    Check("voce: rumore ignorato, frase capita ed eseguita subito", heard == 2 && user == "apri il blocco note" && web.Bodies.Count == 1 && d.Did.Contains("open blocco note"), heard + user + web.Bodies.Count + string.Join(",", d.Did)); a.Stop();
}
// 26. volume del PC, detto come viene
foreach (var (said, want) in new[] { ("alza il volume", "up"), ("alza il volume del PC", "up"), ("alza il volume del pc non quello del video", "up"), ("alza", "up"), ("più forte", "up"), ("un po più piano", "down"), ("abbassa un po' l'audio del computer", "down"), ("volume 30", "30"), ("metti il volume al 70%", "70"), ("volume al massimo", "100"), ("volume a metà", "50"), ("togli l'audio", "mute"), ("riattiva l'audio", "unmute"), ("muto il volume", "mute"),
    ("علّي الصوت", "up"), ("علي صوت الكمبيوتر", "up"), ("وطّي الصوت شوية", "down"), ("وطيه", "down"), ("الصوت على الآخر", "100"), ("اكتم الصوت", "mute"), ("turn the volume up", "up"), ("louder", "up"), ("volume down", "down"),
    ("alza il volume del video", ""), ("علي صوت الفيديو", ""), ("alza il volume di youtube", ""), ("apri chrome", ""), ("alza la finestra", ""), ("cerca un video sul volume", ""), ("abbassa la finestra", ""), ("scrivi più forte", ""), ("vai su", "") })
    Check($"«{said}» → {(want == "" ? "non è il volume del PC" : want)}", (Switches.Volume(said) ?? "") == want, Switches.Volume(said));
foreach (var (said, want) in new[] { ("apri il video", true), ("aprimi quel video", true), ("افتح الفيديو", true), ("شغل فيديو عن القطط", true), ("metti una canzone di Fairuz", true), ("scarica il video", false), ("chiudi il video", false), ("apri la mail", false), ("وقف الفيديو", false) })
    Check($"«{said}»: {(want ? "alla fine il video deve andare" : "niente da far partire")}", Switches.WantsPlaying(said) == want);
foreach (var (name, want) in new[] { ("Pausa scorciatoia da tastiera k", "play"), ("Riproduci (k)", "play"), ("video player", "play"), ("Pause keyboard shortcut k", "play"), ("Schermo intero scorciatoia da tastiera f", "full"), ("Disattiva audio (m)", "mute"), ("Riproduci tutto", ""), ("Video musicale: Pausa caffè", ""), ("Impostazioni", "") })
    Check($"clic su «{name}» → {(want == "" ? "clic normale" : want)}", (Switches.Of(new Step { Do = "click" }, new Target(name, "chrome", "YouTube", false)) ?? "") == want);
foreach (var (say, steps, under, want, title) in new[] {
    ("apri il video", "[{\"do\":\"media\",\"text\":\"play\"},{\"do\":\"click\",\"x\":5,\"y\":5}]", "", true, "apre il video, poi un clic di troppo: resta in riproduzione"),
    ("افتح الفيديو", "[{\"do\":\"click\",\"x\":5,\"y\":5}]", "video player", true, "clic sul video già in riproduzione: non lo ferma"),
    ("metti in pausa il video e abbassa la finestra", "[{\"do\":\"media\",\"text\":\"pause\"},{\"do\":\"click\",\"x\":5,\"y\":5}]", "", false, "pausa, poi un clic di troppo: resta in pausa") })
{
    JsonObject res = null; var (a, f, log, d) = await Boot(new Settings(), async (x, k, m) => { if (m["setup"] != null) await x.Send(Ready); if (Text(m) is string u && !u.StartsWith("[auto")) await x.Send(Call("1", "act", "{\"steps\":" + steps + "}")); if (m["toolResponse"]?["functionResponses"]?[0]?["response"] is JsonObject r) res = (JsonObject)r.DeepClone(); });
    d.Player = true; d.Front = new Target("", "chrome", "Video - YouTube", false); d.Under = new Target(under, "chrome", "Video - YouTube", false);
    await Until(() => a.State == AgentState.Ascolto); a.Say(say); await Until(() => res != null, 6000); Check(title, d.Player == want && res["note"]?.ToString().Contains("as asked") == true, d.Player + " " + res?.ToJsonString() + string.Join(",", d.Did)); a.Stop();
}
{
    // "Alza il volume" e poi solo "ancora": lo fa SkyTech, senza aspettare il modello.
    int part = 0; var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) => { if (m["setup"] != null) await x.Send(Ready); if (m["realtimeInput"]?["audio"] != null) await x.Send(Said(part++ == 0 ? "alza il volume del PC" : "ancora")); });
    await Until(() => a.State == AgentState.Ascolto); a.Audio(new byte[1280]); await Until(() => d.Level == 50); await Task.Delay(1700); a.Audio(new byte[1280]); await Until(() => d.Level == 60, 2000);
    Check("«alza il volume del PC», poi «ancora»", d.Level == 60 && !d.Did.Contains("click"), string.Join(",", d.Did)); a.Stop();
}
{
    var (a, f, log, d) = await Boot(new Settings { Detail = true }, async (x, n, m) => { if (m["setup"] != null) await x.Send(Ready); if (Text(m) is string u && !u.StartsWith("[auto")) await x.Send(Call("1", "act", "{\"steps\":[{\"do\":\"volume\",\"text\":\"30\"}]}")); });
    await Until(() => a.State == AgentState.Ascolto); a.Say("portami il volume del computer a trenta e basta così"); await Until(() => d.Level == 30); await Task.Delay(200);
    Check("il modello regola il volume; il diario dettagliato scrive la frase", d.Level == 30 && log.Any(l => l.StartsWith("richiesta: portami") && l.Contains("volume")), string.Join("|", log)); a.Stop();
}
// 27. promemoria e compiti a orario
{
    var plans = new List<Plan>(); var now = new DateTime(2027, 1, 8, 10, 0, 0); // venerdì
    string Do(string json) => Plans.Handle(plans, J(json), now);
    string r1 = Do("{\"action\":\"add\",\"mode\":\"remind\",\"what\":\"chiamare\",\"at\":\"2027-01-08T10:20\"}");
    Check("promemoria tra 20 minuti", plans.Count == 1 && plans[0].Next == now.AddMinutes(20) && r1.Contains("Friday 2027-01-08 10:20"), r1);
    Check("ora già passata: lo dice", Do("{\"action\":\"add\",\"what\":\"x\",\"at\":\"2027-01-08T09:00\"}").Contains("already passed") && plans.Count == 1);
    Do("{\"action\":\"add\",\"mode\":\"do\",\"what\":\"controlla la posta\",\"at\":\"2027-01-08T09:00\",\"every\":\"day\"}"); Check("ogni giorno alle 9, detto alle 10: da domani", plans[1].Next == new DateTime(2027, 1, 9, 9, 0, 0));
    Do("{\"action\":\"add\",\"mode\":\"do\",\"what\":\"report\",\"at\":\"2027-01-08T09:00\",\"every\":\"workday\"}"); Check("giorni di lavoro: salta il fine settimana", plans[2].Next == new DateTime(2027, 1, 11, 9, 0, 0), "" + plans[2].Next);
    Check("lavoro troppo frequente: rifiutato", Do("{\"action\":\"add\",\"mode\":\"do\",\"what\":\"x\",\"every\":\"minutes\",\"minutes\":2}").StartsWith("not added") && plans.Count == 3);
    Do("{\"action\":\"add\",\"mode\":\"do\",\"what\":\"x\",\"every\":\"minutes\",\"minutes\":60}"); Check("ogni ora, dopo una notte spenta: riparte da adesso", Plans.After(plans[3], now.AddHours(12)) == now.AddHours(13) && Plans.Stale(plans[3], now.AddHours(12)) && !Plans.Stale(plans[3], now.AddMinutes(70)));
    Do("{\"action\":\"add\",\"mode\":\"brief\",\"at\":\"2027-01-09T08:30\",\"every\":\"day\"}"); Do("{\"action\":\"add\",\"mode\":\"brief\",\"at\":\"2027-01-09T07:45\",\"every\":\"day\"}"); Check("un solo riepilogo del mattino", plans.Count(p => p.Mode == "brief") == 1 && plans.Last().Next.Hour == 7);
    Check("PC acceso alle 11: riepilogo sì; alle 20: no", !Plans.Stale(plans.Last(), new DateTime(2027, 1, 9, 11, 0, 0)) && Plans.Stale(plans.Last(), new DateTime(2027, 1, 9, 20, 0, 0)));
    Check("un promemoria perso si mostra lo stesso", !Plans.Stale(plans[0], now.AddDays(2)) && Plans.After(plans[0], now) == null);
    Check("elenco e rimozione", Do("{\"action\":\"list\"}").Contains("1: remind \"chiamare\"") && Do("{\"action\":\"remove\",\"id\":1}") == "removed" && Do("{\"action\":\"remove\",\"id\":1}").StartsWith("no task"));
    Check("frasi che parlano di tempo", Plans.Asked("ricordami tra dieci minuti") && Plans.Asked("ogni giorno alle 18 chiudi le schede") && Plans.Asked("فكّرني بعد ساعة") && Plans.Asked("remind me tomorrow") && !Plans.Asked("riassumi questa pagina"));
}
foreach (var (say, adds, asksFirst, title) in new[] { ("ricordami domani alle 9 di chiamare", 1, 0, "promemoria chiesto: programmato senza domande"), ("riassumi questa pagina", 0, 1, "la pagina prova a programmare: decide la persona"), ("[scheduled job] controlla la posta", 0, 0, "un compito non può crearne altri") })
{
    int added = 0, asks = 0; string told = null; JsonObject res = null;
    var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) => { if (m["setup"] != null) await x.Send(Ready); if (Text(m) is string u && !u.StartsWith("[auto")) { await x.Send(Call("1", "schedule", "{\"action\":\"add\",\"what\":\"x\",\"at\":\"2030-01-01T09:00\"}")); await x.Send(Call("2", "tell", "{\"text\":\"Riga uno\\nRiga due\"}")); } if (m["toolResponse"]?["functionResponses"]?[0] is JsonObject r && r["id"]?.ToString() == "1") res = (JsonObject)r["response"].DeepClone(); });
    a.Schedule = j => { added++; return "added"; }; a.Told += x => told = x; a.ConfirmAsked += w => { asks++; a.Answer(false); };
    await Until(() => a.State == AgentState.Ascolto); a.Say(say); await Until(() => told != null); Check(title, added == adds && asks == asksFirst && told == "Riga uno\nRiga due", added + " " + asks + " " + res?.ToJsonString()); a.Stop();
}
// 28. mira: il pulsante si trova dal nome
{
    var page = new[] { new UiElement("button", "Invia", 1500, 900), new UiElement("link", "Posta inviata", 100, 300), new UiElement("button", "Annulla", 1300, 900), new UiElement("button", "Crea", 80, 120), new UiElement("button", "Crea", 1000, 700), new UiElement("field", "Cerca nella posta", 700, 60) };
    foreach (var (name, near, want) in new (string, (int, int)?, (int, int)?)[] { ("Invia", (1400, 880), (1500, 900)), ("Invia", null, (1500, 900)), ("pulsante Invia in basso a destra", (1450, 890), (1500, 900)), ("Crea", (90, 130), (80, 120)), ("Crea", (980, 720), (1000, 700)), ("cerca nella posta", null, (700, 60)), ("Elimina", (1400, 880), null), ("ANNULLA", null, (1300, 900)) })
    { var e = Aim.Best(name, page, near, 1920); Check($"mira «{name}»{(near == null ? "" : " vicino a " + near)}", (e == null ? null : ((int, int)?)(e.X, e.Y)) == want, "" + e); }
}
async Task<(Agent, List<string>, FakeDesktop, List<string>, List<JsonObject>)> Smart(string[] acts, Func<string, string> think)
{
    var texts = new List<string>(); var outs = new List<JsonObject>(); int id = 0;
    async Task Next(Fake x) { if (id < acts.Length) { string s = acts[id++]; await x.Send(s.StartsWith("[") ? Call("s" + id, "act", "{\"steps\":" + s + "}") : Call("s" + id, "done", s)); } }
    var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) => { if (m["setup"] != null) await x.Send(Ready); if (Text(m) is string u) { texts.Add(u); await Next(x); } if (m["toolResponse"]?["functionResponses"]?[0] is JsonObject r) { outs.Add((JsonObject)r["response"].DeepClone()); if (r["name"]?.ToString() == "act") await Next(x); } }, new Mind(think));
    await Until(() => a.State == AgentState.Ascolto); return (a, log, d, texts, outs);
}
const string End = "{\"status\":\"complete\",\"summary\":\"ok\"}";
{
    var (a, log, d, texts, outs) = await Smart(new[] { "[{\"do\":\"click\",\"name\":\"Crea\",\"x\":10,\"y\":10},{\"do\":\"click\",\"name\":\"Evento\"}]", End }, s => "");
    int looks = 0; d.See = () => ++looks < 4 ? new[] { new UiElement("button", "Crea", 60, 60) } : new[] { new UiElement("button", "Crea", 60, 60), new UiElement("menu", "Evento", 70, 140) };
    a.Say("crea evento"); await Until(() => outs.Count == 2, 6000); Check("clic per nome: aspetta che il menu compaia, una sola azione", d.Hits.SequenceEqual(new[] { (60, 60), (70, 140) }), string.Join(",", d.Hits) + outs[0].ToJsonString()); a.Stop();
}
{
    var (a, log, d, texts, outs) = await Smart(new[] { "[{\"do\":\"click\",\"name\":\"icona a ingranaggio\",\"x\":100,\"y\":100}]", End }, s => s.Contains("Locate one") ? "[250, 750]" : "");
    d.See = () => Array.Empty<UiElement>(); a.Say("apri le opzioni"); await Until(() => outs.Count == 2, 6000); Check("app senza elenco dei pulsanti: guarda lo schermo e corregge la mira", d.Hits.Count == 1 && Math.Abs(d.Hits[0].Item1 - 1439) < 3 && Math.Abs(d.Hits[0].Item2 - 269) < 3, string.Join(",", d.Hits)); a.Stop();
}
{
    var (a, log, d, texts, outs) = await Smart(new[] { "[{\"do\":\"click\",\"name\":\"Pulsante che non esiste\"}]", "[{\"do\":\"click\",\"name\":\"Altro che non esiste\"}]", End }, s => s.Contains("You plan work") ? "1. usa il menu File" : (s.Contains("Locate one") ? "{\"point\":null}" : ""));
    a.Say("salva tutto"); await Until(() => outs.Count == 3, 12000); Check("due tentativi a vuoto: si ferma e riceve un piano", outs[0]["plan"] == null && outs[1]["plan"]?.ToString() == "1. usa il menu File" && d.Hits.Count == 0, outs[1].ToJsonString()); a.Stop();
}
{
    int checks = 0; var (a, log, d, texts, outs) = await Smart(new[] { "[{\"do\":\"open\",\"text\":\"notepad\"},{\"do\":\"type\",\"text\":\"latte\"}]", End, "[{\"do\":\"type\",\"text\":\"pane\"}]", End }, s => s.Contains("You check the work") ? (++checks == 1 ? "MISSING: manca il pane nella lista" : "OK") : "");
    a.Say("apri il blocco note e scrivi latte e pane"); await Until(() => checks == 2, 9000); await Task.Delay(300); Check("lavoro chiuso a metà: la verifica lo riapre una volta", d.Did.Contains("type pane") && texts.Any(x => x.Contains("manca il pane")) && checks == 2 && texts.Count(x => x.Contains("second look")) == 1, string.Join("|", texts) + checks); a.Stop();
}
{
    var (a, log, d, texts, outs) = await Smart(new[] { "[{\"do\":\"open\",\"text\":\"https://www.youtube.com/results?search_query=nodi\"}]", "[{\"do\":\"open\",\"text\":\"https://www.youtube.com\"}]", End }, s => "");
    a.Say("cerca nodi su youtube"); await Until(() => outs.Count == 3, 5000); Check("stesso sito già aperto: non torna alla pagina iniziale", d.Did.Count(k => k.StartsWith("open")) == 1, string.Join(",", d.Did)); a.Stop();
}
{
    var (a, log, d, texts, outs) = await Smart(new[] { "[{\"do\":\"click\",\"x\":5,\"y\":5}]" }, s => ""); d.Asleep = true; a.Say("clicca ok"); await Until(() => outs.Count == 1); Check("schermo bloccato o richiesta di Windows: non clicca, lo dice", d.Hits.Count == 0 && outs[0]["error"].ToString().Contains("protected screen")); a.Stop();
}
Check("schermo intero in più modi", Instant.Spoken("mettilo a schermo intero")?.Keys == "f11" && Instant.Spoken("esci dallo schermo intero")?.Keys == "esc" && Instant.Spoken("كبّر الفيديو")?.Keys == "f11" && Switches.OnPlayer(new Target("", "chrome", "Video - YouTube", false)));
// 29. intelligenza artificiale su questo PC
{
    var o = new Home(); var seen = new List<(string, double)>(); using var l = new Local(o);
    Check("Ollama acceso", await l.RunsAsync(default)); var got = await l.PrepareAsync("", (w, p) => seen.Add((w, p)), default);
    Check("prepara: scarica il modello piccolo e la voce", got == (Local.Eyes, Local.Voice) && o.Pulled.SequenceEqual(new[] { Local.Eyes, Local.Hearing }), got + " " + string.Join(",", o.Pulled));
    Check("prepara: avanzamento da 0 a 1", seen.Count > 2 && seen.All(x => x.Item2 is >= 0 and <= 1) && seen.Last() == ("", 1.0) && seen[^2].Item2 == 1.0, string.Join(",", seen));
    Check("prepara: memoria più grande", o.Made[0]["from"].ToString() == Local.Eyes && o.Made[0]["model"].ToString() == Local.Mine && (int)o.Made[0]["parameters"]["num_ctx"] == 8192, o.Made[0].ToJsonString()); Check("prepara: chi ascolta ha un limite", o.Made[1]["from"].ToString() == Local.Hearing && o.Made[1]["model"].ToString() == Local.Voice && (int)o.Made[1]["parameters"]["num_predict"] == 200, o.Made[1].ToJsonString());
}
{
    var o = new Home { Have = { "qwen3-vl:4b-instruct", "lfm3-audio:latest", "llama3:latest" } }; using var l = new Local(o); var got = await l.PrepareAsync("", (w, p) => { }, default);
    Check("prepara: usa ciò che c'è già", got == ("qwen3-vl:4b-instruct", Local.Voice) && o.Pulled.Count == 0, got + " " + string.Join(",", o.Pulled));
}
{
    var o = new Home { Deaf = true }; using var l = new Local(o); var got = await l.PrepareAsync("", (w, p) => { }, default); Check("voce non disponibile: resta la scrittura", got == (Local.Eyes, "")); var said = new List<string>(); using var slow = new Local(new Home { Mute = true }, said.Add, TimeSpan.FromMilliseconds(300)); var late = slow.PrepareAsync("", (w, p) => { }, default); Check("la voce non risponde: non resta ferma e lo scrive nel diario", await Task.WhenAny(late, Task.Delay(4000)) == late && await late == (Local.Eyes, "") && said.Any(x => x.Contains("in tempo")), string.Join("|", said));
    o = new Home { Broken = "pull model manifest: 412: requires a newer version of Ollama" }; using var l2 = new Local(o); string why = ""; try { await l2.PrepareAsync("", (w, p) => { }, default); } catch (HttpRequestException ex) { why = ex.Message; } Check("scaricamento fallito: dice perché", why.Contains("newer version"), why);
    o = new Home { Off = true }; using var l3 = new Local(o); Check("Ollama spento", !await l3.RunsAsync(default));
}
{
    var s = new Settings { Provider = Provider.Local, LocalEar = Local.Hearing }; var e = Ears.For(s, "locale", "chiave-gemini", "chiave-openai"); Check("sul PC la voce non va a nessuna azienda", e.Address.StartsWith("http://127.0.0.1") && e.Key == "" && Ears.For(new Settings { Provider = Provider.Local }, "locale", "chiave-gemini", "chiave-openai") == null);
    var o = new Home(); using var h = new HttpClient(o); Check("sul PC trascrive", await e.HearAsync(h, Ear.Wav(new byte[3200], 16000), "x", "contesto", default) == "apri chrome" && !o.Form.Contains("contesto") && o.Form.Contains("lfm3-audio"), o.Form.Length > 300 ? o.Form[..300] : o.Form);
}
async Task<(Agent, FakeDesktop, Home, List<string>)> AtHome(string[] says)
{
    var s = new Settings { Provider = Provider.Local, LocalModel = Local.Eyes }; var o = new Home { Says = says }; var d = new FakeDesktop(); var log = new List<string>(); int woke = 0;
    var a = new Agent(s, d, h => new TurnLive(s, Local.Service, "locale", Local.Mine, null, null, null, o, c => { woke++; return Task.CompletedTask; }), x => { lock (log) log.Add(x); }, new Brain(s, "locale", o, null, Local.Service));
    await a.StartAsync(); await Until(() => a.State == AgentState.Ascolto); Check("sul PC: sveglia Ollama prima di collegarsi", woke == 1); return (a, d, o, log);
}
{
    var (a, d, o, log) = await AtHome(new[] { "act|{\"steps\":[{\"do\":\"open\",\"text\":\"notepad\"},{\"do\":\"click\",\"name\":\"Ok\"},{\"do\":\"type\",\"text\":\"latte\"}]}", "done|{\"status\":\"complete\",\"summary\":\"Fatto\"}" });
    string said = ""; a.ReplyText += x => said += x; bool end = false; a.Finished += (x, u) => end = true; a.Say("apri il blocco note, premi ok e poi scrivi la parola latte"); await Until(() => end, 6000);
    var b = o.Bodies[0]; string sys = b["messages"][0]["content"].ToString();
    Check("sul PC: lavora", d.Did.Contains("type latte") && d.Hits.SequenceEqual(new[] { (10, 10) }), string.Join(",", d.Did));
    Check("sul PC: istruzioni brevi e tre strumenti", sys.Length < 2600 && ((JsonArray)b["tools"]).Count == 3 && b["tools"].ToJsonString().Length < 3600, sys.Length + " " + b["tools"].ToJsonString().Length);
    Check("sul PC: nessun piano in parallelo", o.Bodies.Count == 2 && o.Bodies.All(x => x["tools"] != null), o.Bodies.Count + "");
    Check("sul PC: un solo schermo per volta", System.Text.RegularExpressions.Regex.Matches(o.Bodies[1].ToJsonString(), "image_url\":\\{").Count == 1); a.Stop();
}
foreach (var (what, raw) in new[] { ("passi", "```json\n{\"steps\":[{\"do\":\"type\",\"text\":\"pane\"}]}\n```"), ("nome e argomenti", "{\"name\":\"act\",\"arguments\":{\"steps\":[{\"do\":\"type\",\"text\":\"pane\"}]}}"), ("un passo solo", "{\"do\":\"type\",\"text\":\"pane\"}") })
{
    var (a, d, o, log) = await AtHome(new[] { "say|" + raw, "done|{\"status\":\"complete\",\"summary\":\"Fatto\"}" }); string said = ""; a.ReplyText += x => said += x; bool end = false; a.Finished += (x, u) => end = true; a.Say("scrivi pane"); await Until(() => end, 5000);
    Check("sul PC: azione scritta come testo, " + what, d.Did.Contains("type pane") && !said.Contains("steps") && !said.Contains("\"do\""), string.Join(",", d.Did) + said); a.Stop();
}
{
    var (a, d, o, log) = await AtHome(new[] { "say|Il pulsante {Salva} è in alto." }); string said = ""; a.ReplyText += x => said += x; a.Say("che cos'è questo?"); await Until(() => said != ""); Check("sul PC: risposta normale con parentesi", said == "Il pulsante {Salva} è in alto." && d.Did.Count == 0, said); a.Stop();
    var o2 = new Home { Says = new[] { "say|{\"point_2d\": [250, 750]}" } }; var p = await new Brain(new Settings { Provider = Provider.Local }, "locale", o2, null, Local.Service).FindAsync("Salva", new Frame(new byte[10], 1439, 809, 1), default); Check("sul PC: trova un punto da 0 a 1000", p is (0.25, 0.75), p + "");
}
// 30. chiudere una volta sola, stessa pagina una volta sola
foreach (var (said, want) in new (string, int?)[] { ("Chiudi questa pagina.", 1), ("اقفله.", 1), ("Chiudi questa pagina.Anche questa.", 2), ("chiudi tutte le schede", null), ("chiudi due schede", null), ("compila il modulo", null), ("chiudi il blocco note e chiudi chrome", 2), ("أغلق الصفحة", 1), ("close this tab", 1), ("chiudi questa pagina e apri chrome", 1) })
    Check($"chiusure chieste: «{said}»", Switches.Closings(said) == want, Switches.Closings(said) + "");
{
    string w = "[{\"do\":\"keys\",\"keys\":\"ctrl+w\"}]", f = "[{\"do\":\"keys\",\"keys\":\"alt+f4\"}]";
    var (a, log, d, texts, outs) = await Smart(new[] { w, w, w, f, f, End }, s => ""); a.Say("Chiudi questa pagina."); await Until(() => outs.Count == 6, 9000);
    Check("«chiudi questa pagina»: ne chiude una sola", d.Did.Count(x => x.Contains("ctrl+w") || x.Contains("alt+f4")) == 1 && outs[1]["note"].ToString().Contains("already closed"), string.Join(",", d.Did)); a.Stop();
    (a, log, d, texts, outs) = await Smart(new[] { w, w, w, End }, s => ""); a.Say("chiudi tutte le schede"); await Until(() => outs.Count == 4, 9000); Check("«chiudi tutte le schede»: può continuare", d.Did.Count(x => x.Contains("ctrl+w")) == 3, string.Join(",", d.Did)); a.Stop();
    string g = "[{\"do\":\"open\",\"text\":\"https://www.google.com/search?q=anime\"}]"; (a, log, d, texts, outs) = await Smart(new[] { g, g, End }, s => ""); a.Say("cerca anime"); await Until(() => outs.Count == 3, 9000); Check("stessa ricerca: una sola scheda", d.Did.Count(x => x.StartsWith("open")) == 1, string.Join(",", d.Did)); a.Stop();
}
{
    byte[] got = null; var e = new Ear(16000, x => got = x);
    for (int i = 0; i < 10; i++) e.Feed(Tone(0.05, 20)); for (int i = 0; i < 5; i++) e.Feed(Tone(0.05, 6000)); for (int i = 0; i < 9; i++) e.Feed(Tone(0.05, 20)); Check("un «sì» breve arriva lungo più di un secondo", got != null && got.Length - 44 >= 38400, (got?.Length ?? 0) + "");
}
// 31. veloce come una persona: fine della frase, ascolto mentre si collega, pulsanti per nome
static byte[] Tone(double sec, int v, int rate = 16000) { var b = new byte[(int)(rate * sec) * 2]; for (int i = 0; i < b.Length / 2; i++) { short s = (short)(i % 20 < 10 ? v : -v); b[2 * i] = (byte)s; b[2 * i + 1] = (byte)(s >> 8); } return b; }
static bool Closed(JsonObject m) => m["realtimeInput"]?["audioStreamEnd"] != null;
{
    int began = 0, ended = 0; var k = new Talk(16000, 0.28, () => began++, () => ended++); void F(double sec, int v) { for (int i = 0; i < Math.Round(sec / 0.04); i++) k.Feed(Tone(0.04, v)); }
    F(1, 30); Check("silenzio: niente", began == 0 && ended == 0); F(0.04, 8000); F(0.4, 30); Check("un clic non è una frase", ended == 0);
    F(0.8, 6000); Check("comincia a parlare", began >= 1 && ended == 0); F(0.2, 30); Check("pausa breve: non ha finito", ended == 0); F(0.4, 6000); F(0.24, 30); Check("ancora no", ended == 0); F(0.08, 30); Check("dopo 0,28 s ha finito", ended == 1); F(2, 30); Check("una volta sola", ended == 1);
    var quiet = new Talk(16000, 0.28, () => { }, () => ended = 99); for (int i = 0; i < 200; i++) quiet.Feed(Tone(0.04, 300)); Check("rumore di fondo: non è voce", ended == 1);
}
foreach (var (said, want) in new[] { ("apri", true), ("cerca un", true), ("افتح", true), ("apri chrome e", true), ("ابحث عن", true), ("apri chrome", false), ("الإشعارات", false), ("chiudi questa pagina", false), ("", false) }) Check($"frase a metà: «{said}»", Instant.Hanging(said) == want);
{
    var page = new[] { new UiElement("link", "Notifiche, 3 nuove", 1500, 50), new UiElement("button", "Nuovo progetto", 300, 200), new UiElement("link", "Home", 50, 50), new UiElement("link", "Home", 50, 900), new UiElement("button", "Invia", 900, 900), new UiElement("button", "Avanti", 40, 20), new UiElement("tab", "Import (Ctrl+I)", 200, 80), new UiElement("button", "Chiudi", 1900, 10) };
    foreach (var (said, want) in new[] { ("الإشعارات", 1500), ("notifiche", 1500), ("apri le notifiche", 1500), ("Nuovo progetto.", 300), ("مشروع جديد", 300), ("clicca su nuovo progetto", 300), ("import", 200), ("home", 0), ("invia", 0), ("avanti", 0), ("chiudi", 0), ("apri le notifiche e leggile", 0), ("nuovo", 0), ("sì", 0) })
        Check($"pulsante chiamato per nome: «{said}»", (Aim.Called(said, page)?.X ?? 0) == want, Aim.Called(said, page) + "");
}
{
    var ends = new List<long>(); var clock = Stopwatch.StartNew(); var s = new Settings(); var (a, f, log, d) = await Boot(s, async (x, n, m) => { if (m["setup"] != null) await x.Send(Ready); if (Closed(m)) lock (ends) ends.Add(clock.ElapsedMilliseconds); }); await Until(() => a.State == AgentState.Ascolto);
    for (int i = 0; i < 20; i++) a.Audio(Tone(0.04, 6000)); long stop = clock.ElapsedMilliseconds; for (int i = 0; i < 8; i++) { a.Audio(Tone(0.04, 20)); await Task.Delay(40); }
    Check("dice subito al servizio che la frase è finita", await Until(() => ends.Count == 1) && ends[0] - stop < 420, string.Join(",", ends) + " " + stop); a.Stop();
}
{
    // Il collegamento ci mette un secondo: ciò che si dice intanto non si perde.
    int sound = 0, end = 0; var f = new Fake(async (x, n, m) => { if (m["setup"] != null) { await Task.Delay(700); await x.Send(Ready); } if (m["realtimeInput"]?["audio"] != null) sound++; if (Closed(m)) end++; }); var s = new Settings(); var a = new Agent(s, new FakeDesktop(), h => new GeminiLive(s, "k", h, f.Uri), x => { });
    var open = a.StartAsync(); for (int i = 0; i < 20; i++) a.Audio(Tone(0.04, 6000)); for (int i = 0; i < 9; i++) a.Audio(Tone(0.04, 20)); bool before = sound == 0; await open; Check("parla mentre si collega: arriva tutto, in ordine", before && await Until(() => sound == 29 && end == 1), sound + " " + end); a.Stop();
}
{
    // Pulsante detto per nome: parte da solo, e il modello non lo ripreme.
    var outs = new List<JsonObject>(); var clock = new Stopwatch(); bool said = false; var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) => { if (m["setup"] != null) await x.Send(Ready); if (Closed(m) && !said) { said = true; await x.Send("{\"serverContent\":{\"inputTranscription\":{\"text\":\"الإشعارات\"}}}"); await Task.Delay(500); await x.Send(Call("n1", "act", "{\"steps\":[{\"do\":\"click\",\"name\":\"Notifiche\"}]}")); } if (m["toolResponse"]?["functionResponses"]?[0] is JsonObject r) outs.Add((JsonObject)r["response"].DeepClone()); });
    d.See = () => new[] { new UiElement("link", "Notifiche", 700, 40), new UiElement("button", "Elimina", 900, 40) }; d.Under = new Target("Notifiche", "chrome", "Facebook", false); await Until(() => a.State == AgentState.Ascolto);
    for (int i = 0; i < 15; i++) a.Audio(Tone(0.04, 6000)); for (int i = 0; i < 9; i++) a.Audio(Tone(0.04, 20)); clock.Start(); await Until(() => d.Hits.Count == 1); long took = clock.ElapsedMilliseconds; await Until(() => outs.Count == 1);
    Check("«الإشعارات»: preme Notifiche da solo, una volta", d.Hits.SequenceEqual(new[] { (700, 40) }) && took < 400 && outs.Count == 1 && outs[0]["output"].ToString().Contains("already done"), took + " ms " + string.Join(",", d.Hits) + (outs.Count > 0 ? outs[0].ToJsonString() : "")); a.Stop();
}
foreach (var (what, under) in new[] { ("la pagina è cambiata", new Target("Altro", "chrome", "Facebook", false)), ("pulsante che elimina", new Target("Elimina account", "chrome", "Facebook", false)) })
{
    string name = under.Name == "Altro" ? "Notifiche" : under.Name; bool said = false; var (a, f, log, d) = await Boot(new Settings(), async (x, n, m) => { if (m["setup"] != null) await x.Send(Ready); if (Closed(m) && !said) { said = true; await x.Send("{\"serverContent\":{\"inputTranscription\":{\"text\":\"" + name + "\"}}}"); } });
    d.See = () => new[] { new UiElement("button", name, 700, 40) }; d.Under = under; await Until(() => a.State == AgentState.Ascolto); for (int i = 0; i < 15; i++) a.Audio(Tone(0.04, 6000)); for (int i = 0; i < 9; i++) a.Audio(Tone(0.04, 20)); await Until(() => said); await Task.Delay(700); Check("per nome, ma non preme da solo: " + what, said && d.Hits.Count == 0, string.Join(",", d.Hits)); a.Stop();
}
Console.WriteLine(bad == 0 ? "\nTUTTO OK" : $"\n{bad} ERRORI"); return bad;

class Voice(string[] words) : HttpMessageHandler { int _i; protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(new JsonObject { ["candidates"] = new JsonArray(new JsonObject { ["content"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = words[Math.Min(_i++, words.Length - 1)] }) } }) }.ToJsonString()) }); }
class Planning : HttpMessageHandler { protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) { await Task.Delay(1500, c); return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"1. apri il sito\"}]}}]}") }; } }
class Slow : HttpMessageHandler { protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) { await Task.Delay(34000, c); return new HttpResponseMessage(HttpStatusCode.OK); } }
class FakeDesktop : IDesktop
{
    public readonly List<string> Did = new(); ulong _h = 1;
    public (int, int, int, int) Screen => (0, 0, 1920, 1080);
    (int Left, int Top, int Width, int Height) IDesktop.Screen => Screen;
    public Frame Capture() => new Frame(new byte[] { 1, 2, 3 }, 1280, 720, _h);
    public async Task<Frame> SettleAsync(CancellationToken c) { await Task.Delay(60, c); return Capture(); }
    Task D(string s) { lock (Did) Did.Add(s); _h++; return Task.CompletedTask; }
    public void Point(int x, int y) { lock (Did) Did.Add("punta"); }
    public Task MoveAsync(int x, int y, CancellationToken c) => D("move"); public Task ClickAsync(int x, int y, string b, int n, CancellationToken c) { Hits.Add((x, y)); if (Player != null && Under.Name == "") Player = !Player; return D("click"); }
    public Task DragAsync(int x, int y, int a, int b, CancellationToken c) => D("drag"); public Task ScrollAsync(int x, int y, string d, int n, CancellationToken c) => D("scroll");
    public bool? Player; public Task<bool> MediaAsync(bool play, bool here, CancellationToken c) { if (!here) D("media " + (play ? "play" : "pause")); if (Player != null) Player = play; return Task.FromResult(Player != null); }
    public int Level = 40; public string Volume(string to) { Level = to == "up" ? Level + 10 : to == "down" ? Level - 10 : int.TryParse(to, out int n) ? n : Level; D("volume " + to); return Level + "%"; }
    public Task TypeAsync(string t, CancellationToken c) => D("type " + t); public Task PressAsync(string k, CancellationToken c) => D("keys " + k);
    public async Task<string> OpenAsync(string t, CancellationToken c) { await D("open " + t); return ""; }
    public HashSet<string> Apps = new() { "blocco note", "whatsapp", "claude", "كلود", "chrome", "كروم" }; public string Known(string n) => Apps.Contains(n) ? n : null; public string LockedTitle; public string Locked() => LockedTitle;
    public Target Under = new("", "x", "", false); public Target TargetAt(int x, int y) => Under; public Target Front = new("", "notepad", "Blocco note", false); public Target Focused() => Front;
    public Func<IReadOnlyList<UiElement>> See = () => new[] { new UiElement("button", "Ok", 10, 10) }; public Task<IReadOnlyList<UiElement>> ElementsAsync(CancellationToken c) => Task.FromResult(See()); public readonly List<(int, int)> Hits = new();
    public bool Asleep; public bool Awake() => !Asleep; public void Draw(IReadOnlyList<Mark> m) { } public void ClearMarks() { }
}
class Fake
{
    static int _port = 18100; readonly HttpListener _l = new(); WebSocket _ws; readonly SemaphoreSlim _g = new(1); int _n; public Uri Uri;
    public Fake(Func<Fake, int, JsonObject, Task> script)
    {
        int p = Interlocked.Increment(ref _port); _l.Prefixes.Add($"http://127.0.0.1:{p}/"); _l.Start(); Uri = new Uri($"ws://127.0.0.1:{p}/");
        _ = Task.Run(async () => { while (true) { var c = await _l.GetContextAsync(); var ws = (await c.AcceptWebSocketAsync(null)).WebSocket; int n = ++_n; _ws = ws; _ = Task.Run(async () => {
            var b = new byte[1 << 20]; var ms = new MemoryStream();
            try { while (true) { var r = await ws.ReceiveAsync(b, default); if (r.MessageType == WebSocketMessageType.Close) break; ms.Write(b, 0, r.Count); if (!r.EndOfMessage) continue; var m = (JsonObject)JsonNode.Parse(Encoding.UTF8.GetString(ms.ToArray())); ms.SetLength(0); _ = script(this, n, m); } } catch { } }); } });
    }
    public async Task Send(string s) { await _g.WaitAsync(); try { await _ws.SendAsync(Encoding.UTF8.GetBytes(s), WebSocketMessageType.Text, true, default); } finally { _g.Release(); } }
    public Task Close(string why) => _ws.CloseAsync(WebSocketCloseStatus.InvalidPayloadData, why, default);
}

class SlowVoice : HttpMessageHandler
{
    int _n;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c)
    {
        await Task.Delay(Interlocked.Increment(ref _n) == 1 ? 4000 : 200, c);
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"sì\\nyes\"}]}}]}") };
    }
}
/// <summary>Finto servizio a turni: risponde come Claude o come OpenAI e controlla che la conversazione sia valida.</summary>
class Web(Func<int, JsonObject, string> script) : HttpMessageHandler
{
    public readonly Func<int, JsonObject, string> Script = script; public readonly List<JsonObject> Bodies = new(); public bool Claude; public string Wrong = "", Models = "[]"; public int Images;
    public static string Say(string text) => "say|" + text; public static string Act(string id, string name, string args, string text = "") => $"act|{id}|{name}|{text}|{args}";
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c)
    {
        if (Claude ? !(r.Headers.Contains("x-api-key") && r.Headers.Contains("anthropic-version")) : r.Headers.Authorization?.Parameter != "chiave") Wrong += " intestazioni";
        if (r.Method == HttpMethod.Get) return new(HttpStatusCode.OK) { Content = new StringContent("{\"data\":" + Models + "}") };
        var body = J(await r.Content.ReadAsStringAsync(c)); int n; lock (Bodies) { Bodies.Add(body); n = Bodies.Count; } Valid(body); await Task.Delay(30, c);
        string s = Script(n, body); if (char.IsDigit(s[0])) return new((HttpStatusCode)int.Parse(s[..3])) { Content = new StringContent(new JsonObject { ["error"] = new JsonObject { ["message"] = s[4..] } }.ToJsonString()) };
        var p = s.Split('|', 5); var o = new StringBuilder(); void E(JsonObject j) => o.Append("event: x\ndata: " + j.ToJsonString() + "\n\n"); JsonObject Q(string x) => J(x);
        string text = p[0] == "say" ? p[1] : p[3];
        if (Claude)
        {
            E(Q("{\"type\":\"message_start\"}")); E(Q("{\"type\":\"content_block_start\",\"index\":0,\"content_block\":{\"type\":\"thinking\",\"thinking\":\"\",\"signature\":\"\"}}")); E(Q("{\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"signature_delta\",\"signature\":\"firma\"}}"));
            if (text != "") { E(Q("{\"type\":\"content_block_start\",\"index\":1,\"content_block\":{\"type\":\"text\",\"text\":\"\"}}")); E(new JsonObject { ["type"] = "content_block_delta", ["index"] = 1, ["delta"] = new JsonObject { ["type"] = "text_delta", ["text"] = text } }); }
            if (p[0] == "act") { E(new JsonObject { ["type"] = "content_block_start", ["index"] = 2, ["content_block"] = new JsonObject { ["type"] = "tool_use", ["id"] = p[1], ["name"] = p[2], ["input"] = new JsonObject() } }); foreach (string part in new[] { p[4][..5], p[4][5..] }) E(new JsonObject { ["type"] = "content_block_delta", ["index"] = 2, ["delta"] = new JsonObject { ["type"] = "input_json_delta", ["partial_json"] = part } }); }
            E(Q("{\"type\":\"ping\"}")); E(Q("{\"type\":\"message_stop\"}"));
        }
        else
        {
            if (text != "") E(new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject { ["content"] = text } }) });
            if (p[0] == "act") { bool first = true; foreach (string part in new[] { p[4][..5], p[4][5..] }) { var f = new JsonObject { ["arguments"] = part }; var call = new JsonObject { ["index"] = 0, ["function"] = f }; if (first) { call["id"] = p[1]; f["name"] = p[2]; first = false; } E(new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject { ["tool_calls"] = new JsonArray(call) } }) }); } }
            E(Q("{\"choices\":[],\"usage\":{}}")); o.Append("data: [DONE]\n\n");
        }
        return new(HttpStatusCode.OK) { Content = new StringContent(o.ToString()) };
    }
    static JsonObject J(string s) => (JsonObject)JsonNode.Parse(s);
    void Valid(JsonObject body)
    {
        var m = ((JsonArray)body["messages"]).Cast<JsonObject>().ToList(); Images = Math.Max(Images, body.ToJsonString().Split("image/jpeg").Length - 1);
        if (Claude && m[0]["role"].ToString() != "user") Wrong += " primo messaggio non della persona";
        for (int i = 0; i < m.Count; i++)
        {
            if (m[i]["role"].ToString() != "assistant") { if (Claude && i > 0 && m[i]["content"] is JsonArray u) foreach (var b in u.Where(b => b["type"].ToString() == "tool_result")) if (!m[i - 1].ToJsonString().Contains("\"id\":\"" + b["tool_use_id"] + "\"")) Wrong += " risposta orfana"; if (!Claude && m[i]["role"].ToString() == "tool" && !m.Take(i).Any(x => x.ToJsonString().Contains("\"id\":\"" + m[i]["tool_call_id"] + "\""))) Wrong += " risposta orfana"; if (m[i]["content"] is JsonArray { Count: 0 }) Wrong += " messaggio vuoto"; continue; }
            var ids = Claude ? ((JsonArray)m[i]["content"]).Where(b => b["type"].ToString() == "tool_use").Select(b => b["id"].ToString()).ToList() : (m[i]["tool_calls"] as JsonArray ?? new()).Select(b => b["id"].ToString()).ToList();
            if (Claude && ((JsonArray)m[i]["content"])[0]["signature"]?.ToString() != "firma") Wrong += " ragionamento cambiato";
            foreach (string id in ids) if (i + 1 >= m.Count || !m[i + 1].ToJsonString().Contains(id)) Wrong += " azione " + id + " senza risposta";
        }
    }
}
class Mind(Func<string, string> think) : HttpMessageHandler { protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) { string s = think(await r.Content.ReadAsStringAsync(c)); return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(new JsonObject { ["candidates"] = new JsonArray(new JsonObject { ["content"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = s }) } }) }.ToJsonString()) }; } }
/// Un finto Ollama con le risposte descritte nella sua documentazione.
class Home : HttpMessageHandler
{
    public List<string> Have = new(), Pulled = new(); public readonly List<JsonObject> Made = new(); public bool Deaf, Off, Mute; public string Broken = "", Form = ""; public string[] Says = Array.Empty<string>(); public readonly List<JsonObject> Bodies = new();
    static HttpResponseMessage Ok(string s) => new(HttpStatusCode.OK) { Content = new StringContent(s) };
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c)
    {
        if (Off) throw new HttpRequestException("connection refused"); if (r.RequestUri.Host != "127.0.0.1") throw new Exception("esce dal PC: " + r.RequestUri); string path = r.RequestUri.AbsolutePath;
        if (path == "/api/version") return Ok("{\"version\":\"0.41.0\"}"); if (path == "/v1/models") return Ok("{\"data\":[{\"id\":\"skytech-locale:latest\"}]}");
        if (path == "/api/tags") return Ok("{\"models\":[" + string.Join(",", Have.Select(x => "{\"name\":\"" + x + "\"}")) + "]}");
        string text = await r.Content.ReadAsStringAsync(c);
        if (path == "/v1/audio/transcriptions") { Form = text; if (Mute) await Task.Delay(-1, c); return Deaf ? new(HttpStatusCode.BadRequest) { Content = new StringContent("{\"error\":{\"message\":\"model does not support audio\"}}") } : Ok("{\"text\":\" apri chrome \"}"); }
        var j = (JsonObject)JsonNode.Parse(text);
        if (path == "/api/pull") { if (Broken != "") return Ok("{\"status\":\"pulling manifest\"}\n{\"error\":\"" + Broken + "\"}\n"); Pulled.Add(j["model"].ToString()); return Ok("{\"status\":\"pulling manifest\"}\n{\"status\":\"pulling a\",\"digest\":\"a\",\"total\":100}\n{\"status\":\"pulling a\",\"digest\":\"a\",\"total\":100,\"completed\":60}\n{\"status\":\"pulling a\",\"digest\":\"a\",\"total\":100,\"completed\":100}\n{\"status\":\"success\"}\n"); }
        if (path == "/api/create") { Made.Add(j); return Ok("{\"status\":\"success\"}\n"); }
        string[] p; lock (Bodies) { Bodies.Add(j); p = Says[Math.Min(Bodies.Count, Says.Length) - 1].Split('|', 2); }
        if (j["stream"]?.ToString() != "true") return Ok(new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["message"] = new JsonObject { ["content"] = p[1] } }) }.ToJsonString());
        var delta = p[0] == "say" ? new JsonObject { ["content"] = p[1] } : new JsonObject { ["content"] = "", ["tool_calls"] = new JsonArray(new JsonObject { ["index"] = 0, ["id"] = "call_" + Bodies.Count, ["type"] = "function", ["function"] = new JsonObject { ["name"] = p[0], ["arguments"] = p[1] } }) };
        return Ok("data: " + new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["index"] = 0, ["delta"] = delta }) }.ToJsonString() + "\n\ndata: [DONE]\n\n");
    }
}
