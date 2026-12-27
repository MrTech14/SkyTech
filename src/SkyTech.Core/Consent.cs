using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SkyTech.Core;

/// <summary>Capisce se una risposta detta o scritta è un sì, un no o altro. Nel dubbio non è un sì.</summary>
public static partial class Consent
{
	private const string Yes = "s[iìí]|ok|okay|okey|va bene|certo|vai|vai pure|procedi|procedi pure|confermo|conferma|confermato|fallo|fai pure|fai|invia|inviala|invialo|manda|mandala|mandalo|d'accordo|perfetto|yes|yeah|yep|sure|do it|go ahead|proceed|confirm|send it|ايوه|أيوه|ايوا|أيوا|اه|آه|نعم|تمام|موافق|ماشي|كمل|نفذ|ابعت|ابعتها|يلا|أكد|اكد|أوافق|اوافق|تابع|أرسل|ارسل|vale|claro|adelante|hazlo|confirmo|oui|vas y|allez y|bien sûr|confirme|ja|klar|gerne|bestätige|bestätigt|sim|pode|evet|tamam|onayla|да|давай|хорошо|подтверждаю|tak|是|是的|好|好的|可以|对|确认|はい|お願いします|確認|네|예|응|확인|हाँ|हां|जी हाँ|ठीक है";

	private const string Extra = "per favore|grazie|allora|pure|dai|adesso|ora|subito|skytech|sky tech|please|now|من فضلك|لو سمحت";

	[GeneratedRegex("^((" + Extra + ") )*(" + Yes + ")( (" + Yes + "|" + Extra + "))*$")]
	private static partial Regex YesOnly();

	[GeneratedRegex("(^| )(procedi|confermo|conferma|confermato|go ahead|proceed|confirm|موافق|كمل|نفذ|أكد|اكد|أوافق|اوافق|تابع|adelante|confirmo|confirme|vas y|allez y|bestätige|bestätigt|onayla|подтверждаю|确认|確認|확인)( |$)")]
	private static partial Regex Clear();

	[GeneratedRegex("(^| )(no|non|nono|fermati|fermo|ferma|annulla|stop|aspetta|lascia stare|lascia perdere|niente|nope|don't|dont|not|cancel|wait|لا|لأ|لاء|استنى|وقف|توقف|بلاش|الغي|الغ|مش|ماتبعتش|detente|cancela|espera|arrête|arrete|annule|attends|nein|nicht|stopp|abbrechen|warte|não|nao|hayır|hayir|iptal|нет|не|стой|отмена|подожди|nie|nu)( |$)|不|别|取消|停|いいえ|いや|やめ|だめ|ダメ|キャンセル|아니|취소|नहीं|रुको")]
	private static partial Regex No();

	[GeneratedRegex("pag(o|a|h|amento)|acquist|compr|denaro|euro|€|ordin|abbon|bonific|trasfer|elimin|cancell|svuot|formatt|disinstall|ripristin|definitiv|\\b(pay|buy|purchase|delete|erase|uninstall|wipe|transfer|order|subscri|money|permanent)|دفع|شراء|شتري|اشترك|اشتراك|تحويل|يورو|دولار|جنيه|فلوس|حذف|مسح|نهائي|تثبيت|supprim|effac|achet|payer|payez|lösch|kauf|bezahl|zahl|borrar|excluir|apagar|satın|ödeme|удал|куп|оплат|перевод|删除|购买|支付|付款|转账|削除|購入|支払|삭제|결제|구매", RegexOptions.IgnoreCase)]
	private static partial Regex Costly();

	/// <summary>Soldi e cancellazioni: a voce serve "procedi" o "confermo", un semplice "sì" sentito per caso non basta.</summary>
	public static bool Heavy(string why)
	{
		return Costly().IsMatch(why);
	}

	[GeneratedRegex("\\b(vuoi che|posso|procedo|devo|continuo|vado avanti|confermi|va bene se|ti va bene|sei sicuro|shall i|should i|do you want me to|would you like me to|can i|may i|proceed|go ahead|are you sure|is it ok)\\b|تحب|تريدني|عايزني|عاوزني|[أا]كمل|[أا]تابع|متأكد|متاكد|[أا]بدأ", RegexOptions.IgnoreCase)]
	private static partial Regex Permission();

	[GeneratedRegex("\\b(o|oppure|or|quale|quali|which|what|who|chi|dove|where|altro|else|anything|aiut\\w*|help|أو|او|ولا|أي|اي|مين|فين|تاني|حاجة|شيء)\\b", RegexOptions.IgnoreCase)]
	private static partial Regex Choice();

	[GeneratedRegex("ricord|memorizz|tieni a mente|(d'|da )ora in (poi|avanti)|\\bsempre\\b|remember|from now on|always|افتكر|فاكر|تذكر|احفظ|دايما|دائما", RegexOptions.IgnoreCase)]
	private static partial Regex RememberWords();

	/// <summary>Il modello chiede il permesso di fare ciò che gli è già stato chiesto. Una scelta vera o una cosa pericolosa restano domande.</summary>
	public static bool Needless(string reply)
	{
		return Regex.IsMatch(reply, "[?؟？]\\W*$") && Permission().IsMatch(reply) && !Choice().IsMatch(reply) && !Heavy(reply);
	}

	/// <summary>Vero se è la persona a chiedere di ricordare qualcosa.</summary>
	public static bool Remember(string ask)
	{
		return RememberWords().IsMatch(ask);
	}

	/// <summary>Come sopra, per qualsiasi lingua: guarda anche la traduzione inglese. Un no in una delle due vale no.</summary>
	public static bool? Read(string said, string english, bool heavy)
	{
		bool? a = Read(said, heavy);
		bool? b = Read(english, heavy);
		if (a == false || b == false)
		{
			return false;
		}
		return a ?? b;
	}

	public static bool? Read(string said, bool heavy)
	{
		string text = Regex.Replace(said.ToLowerInvariant().Replace('’', '\''), "[^\\p{L}\\p{M}\\p{N}' ]+", " ");
		// Vocali e allungamenti arabi: «كمّل» e «كمل» sono la stessa parola.
		text = Regex.Replace(text, "[\u064B-\u0652\u0640]", "");
		text = Regex.Replace(text, "\\s+", " ").Trim();
		if (text.Length == 0)
		{
			return null;
		}
		if (No().IsMatch(text))
		{
			return false;
		}
		if (YesOnly().IsMatch(text) && (!heavy || Clear().IsMatch(text)))
		{
			return true;
		}
		return null;
	}
}

/// <summary>Ritaglia una frase dal microfono: parte quando qualcuno parla e finisce dopo un po' di silenzio.</summary>
public sealed class Ear(int rate, Action<byte[]> phrase, double pause = 0.35, double longest = 8.0, Action? started = null)
{
	private readonly List<byte[]> _before = new List<byte[]>();

	private readonly List<byte[]> _now = new List<byte[]>();

	private double _floor = 250.0;

	private double _loud;

	private double _quiet;

	private double _length;

	private double _skip = 0.25;

	public void Feed(ReadOnlySpan<byte> pcm)
	{
		double seconds = (double)pcm.Length / 2.0 / (double)rate;
		if (_skip > 0.0)
		{
			// Coda della frase detta prima che comparisse la domanda.
			_skip -= seconds;
			return;
		}
		double sum = 0.0;
		int count = pcm.Length / 2;
		for (int i = 0; i < count; i++)
		{
			short v = (short)(pcm[2 * i] | (pcm[2 * i + 1] << 8));
			sum += (double)v * (double)v;
		}
		double level = Math.Sqrt(sum / (double)Math.Max(1, count));
		bool voice = level > Math.Max(450.0, _floor * 3.0);
		byte[] chunk = pcm.ToArray();
		if (_now.Count == 0)
		{
			if (!voice)
			{
				_floor = _floor * 0.95 + level * 0.05;
				_loud = 0.0;
				_before.Add(chunk);
				if (_before.Count > 7)
				{
					_before.RemoveAt(0);
				}
				return;
			}
			_now.AddRange(_before);
			_before.Clear();
			_quiet = 0.0;
			_length = 0.0;
			started?.Invoke();
		}
		_now.Add(chunk);
		_length += seconds;
		if (voice)
		{
			_loud += seconds;
			_quiet = 0.0;
		}
		else
		{
			_quiet += seconds;
		}
		if (_quiet >= pause || _length >= longest)
		{
			// Un "sì" dura meno di un secondo e alcuni servizi lo rifiutano: il resto è silenzio.
			int spare = Math.Max(0, (int)((double)rate * 1.2) * 2 - _now.Sum((byte[] c) => c.Length));
			byte[] all = _now.SelectMany((byte[] c) => c).Concat(new byte[spare]).ToArray();
			bool enough = _loud >= 0.12;
			_now.Clear();
			_loud = 0.0;
			if (enough)
			{
				phrase(Wav(all, rate));
			}
		}
	}

	public static byte[] Wav(byte[] pcm, int rate)
	{
		System.IO.MemoryStream memoryStream = new System.IO.MemoryStream();
		using System.IO.BinaryWriter w = new System.IO.BinaryWriter(memoryStream);
		w.Write("RIFF"u8);
		w.Write(36 + pcm.Length);
		w.Write("WAVEfmt "u8);
		w.Write(16);
		w.Write((short)1);
		w.Write((short)1);
		w.Write(rate);
		w.Write(rate * 2);
		w.Write((short)2);
		w.Write((short)16);
		w.Write("data"u8);
		w.Write(pcm.Length);
		w.Write(pcm);
		w.Flush();
		return memoryStream.ToArray();
	}
}
