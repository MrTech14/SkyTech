using System;

namespace SkyTech.Core;

/// <summary>
/// Sente sul PC quando la persona comincia a parlare e quando ha finito, senza aspettare che se ne accorga il servizio.
/// </summary>
/// <param name="pause">Secondi di silenzio dopo i quali la frase è finita.</param>
public sealed class Talk(int rate, double pause, Action began, Action ended)
{
	private double _floor = 250.0;

	private double _loud;

	private double _quiet;

	private bool _on;

	public void Feed(ReadOnlySpan<byte> pcm)
	{
		double seconds = (double)pcm.Length / 2.0 / (double)rate;
		double sum = 0.0;
		for (int i = 0; i + 1 < pcm.Length; i += 2)
		{
			short v = (short)(pcm[i] | (pcm[i + 1] << 8));
			sum += (double)v * (double)v;
		}
		double level = Math.Sqrt(sum / (double)Math.Max(1, pcm.Length / 2));
		bool voice = level > Math.Max(450.0, _floor * 3.0);
		if (voice)
		{
			_loud += seconds;
			_quiet = 0.0;
			if (!_on && _loud >= 0.08)
			{
				_on = true;
				began();
			}
			return;
		}
		_quiet += seconds;
		if (!_on)
		{
			_floor = _floor * 0.95 + level * 0.05;
		}
		if (_quiet >= pause)
		{
			// Un colpo di tosse o un clic non è una frase.
			bool phrase = _on && _loud >= 0.2;
			_on = false;
			_loud = 0.0;
			if (phrase)
			{
				ended();
			}
		}
	}
}
