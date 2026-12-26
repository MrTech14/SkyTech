using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows.Forms;
using System.Windows.Threading;
using SkyTech.Core;

namespace SkyTech.App;

/// <summary>Ciò che SkyTech fa di sua iniziativa mentre il PC è acceso: promemoria, compiti a orario, riepilogo del mattino.</summary>
public partial class App
{
	/// <summary>Secondi senza mouse e tastiera dopo i quali si considera che la persona non stia usando il PC.</summary>
	private const double Away = 45.0;

	private List<Plan> _plans = new List<Plan>();

	private readonly DispatcherTimer _clock = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(10.0)
	};

	/// <summary>Compito in corso, avviato da SkyTech e non dalla persona.</summary>
	private Plan? _job;

	/// <summary>Compiti per cui la domanda è già sullo schermo.</summary>
	private readonly HashSet<int> _offered = new HashSet<int>();

	private TasksWindow? _tasks;

	private void Initiative()
	{
		_plans = Store.LoadPlans();
		_clock.Tick += (object? _, EventArgs _) => Look();
		_clock.Start();
	}

	private void PlansChanged()
	{
		Store.SavePlans(_plans);
		_tasks?.Fill();
	}

	private string Schedule(JsonObject args)
	{
		// Arriva dal filo dell'agente; elenco e finestra vivono in quello dell'interfaccia.
		return Dispatcher.Invoke(() =>
		{
			string answer = Plans.Handle(_plans, args, DateTime.Now);
			PlansChanged();
			return answer;
		});
	}

	private void Look()
	{
		DateTime now = DateTime.Now;
		if (_busy || _plans.FirstOrDefault((Plan p) => p.Next <= now && !_offered.Contains(p.Id)) is not Plan due)
		{
			// Domanda già sullo schermo: se la persona si è allontanata, si parte.
			if (!_busy && _agent == null && Native.IdleSeconds() >= Away && _plans.FirstOrDefault((Plan p) => p.Next <= now && _offered.Contains(p.Id)) is Plan waiting)
			{
				Perform(waiting);
			}
			return;
		}
		if (Plans.Stale(due, now))
		{
			Store.Log("compito saltato: il PC era spento");
			Advance(due);
			return;
		}
		if (due.Mode == "remind" || _s.GuideOnly)
		{
			Advance(due);
			_panel.Show();
			_panel.Note(Tongue.Of("Promemoria") + ": " + due.What);
			Notify(due.What);
			return;
		}
		if (_agent != null)
		{
			return;
		}
		if (Native.IdleSeconds() >= Away)
		{
			Perform(due);
			return;
		}
		_offered.Add(due.Id);
		string ask = (due.Mode == "brief") ? Tongue.Of("Buongiorno. Preparo il riepilogo di oggi?") : Tongue.Of("È ora: {0}", due.What);
		_panel.Show();
		_panel.Problem(ask, Tongue.Of("Fallo ora"), () => Perform(due), Tongue.Of("Più tardi"), () => Postpone(due));
		Notify(ask);
	}

	/// <summary>Passa alla volta dopo; se era una sola lo toglie.</summary>
	private void Advance(Plan p)
	{
		_offered.Remove(p.Id);
		if (Plans.After(p, DateTime.Now) is DateTime next)
		{
			p.Next = next;
		}
		else
		{
			_plans.Remove(p);
		}
		PlansChanged();
	}

	private void Postpone(Plan p)
	{
		_offered.Remove(p.Id);
		if (p.Every.Length > 0)
		{
			// L'orario di sempre non cambia: si aggiunge una volta sola, tra mezz'ora.
			Plan once = new Plan
			{
				Id = _plans.Max((Plan x) => x.Id) + 1,
				What = p.What,
				Mode = p.Mode,
				Next = DateTime.Now.AddMinutes(30.0)
			};
			Advance(p);
			_plans.Add(once);
		}
		else
		{
			p.Next = DateTime.Now.AddMinutes(30.0);
		}
		PlansChanged();
	}

	internal void Perform(Plan p)
	{
		if (_agent != null || _busy || Key().Length == 0)
		{
			return;
		}
		Store.Log("compito avviato da SkyTech: " + p.Mode);
		_job = p;
		if (p.Next <= DateTime.Now)
		{
			Advance(p);
		}
		_pending = Plans.Order(p, Tongue.Name(_s.Ui));
		Start(mic: false);
		_panel.Line((p.Mode == "brief") ? Tongue.Of("Riepilogo del mattino") : p.What);
	}

	/// <summary>Il compito è finito: la sessione si chiude, a meno che la persona non sia lì a rispondere.</summary>
	private void JobDone(Agent a, bool needsUser)
	{
		_job = null;
		if (needsUser || Native.IdleSeconds() < Away)
		{
			return;
		}
		DispatcherTimer wait = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(3.0)
		};
		wait.Tick += (object? _, EventArgs _) =>
		{
			wait.Stop();
			if (_agent == a && a.State == AgentState.Ascolto)
			{
				Stop();
			}
		};
		wait.Start();
	}

	private void Notify(string text)
	{
		_tray?.ShowBalloonTip(8000, _s.Name, text, ToolTipIcon.None);
	}

	private void ShowTasks()
	{
		if (_tasks != null)
		{
			_tasks.Activate();
			return;
		}
		_tasks = new TasksWindow(_plans, PlansChanged, Perform);
		_tasks.Closed += (object? _, EventArgs _) => _tasks = null;
		_tasks.Show();
	}
}
