using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace MegaCrit.Sts2.Core.AutoSlay.Scenarios;

/// <summary>
/// One executable line of a scenario script. The subtypes are the complete set: a parsed script
/// cannot hold a line that is neither a directive nor a console command.
/// </summary>
public abstract record ScenarioStatement
{
	/// <summary>
	/// A line handed to the dev console verbatim.
	/// </summary>
	public sealed record ConsoleLine : ScenarioStatement
	{
		public string Text { get; init; }

		/// <summary>
		/// A line handed to the dev console verbatim.
		/// </summary>
		public ConsoleLine(int LineNumber, string Text)
		{
			this.Text = Text;
			base._002Ector(LineNumber);
		}

		[CompilerGenerated]
		public void Deconstruct(out int LineNumber, out string Text)
		{
			LineNumber = base.LineNumber;
			Text = this.Text;
		}
	}

	/// <summary>
	/// `wait &lt;condition&gt;`.
	/// </summary>
	public sealed record WaitForCondition : ScenarioStatement
	{
		public ScenarioWaitCondition Condition { get; init; }

		/// <summary>
		/// `wait &lt;condition&gt;`.
		/// </summary>
		public WaitForCondition(int LineNumber, ScenarioWaitCondition Condition)
		{
			this.Condition = Condition;
			base._002Ector(LineNumber);
		}

		[CompilerGenerated]
		public void Deconstruct(out int LineNumber, out ScenarioWaitCondition Condition)
		{
			LineNumber = base.LineNumber;
			Condition = this.Condition;
		}
	}

	/// <summary>
	/// `wait &lt;seconds&gt;`.
	/// </summary>
	public sealed record WaitForDuration : ScenarioStatement
	{
		public float Seconds { get; init; }

		/// <summary>
		/// `wait &lt;seconds&gt;`.
		/// </summary>
		public WaitForDuration(int LineNumber, float Seconds)
		{
			this.Seconds = Seconds;
			base._002Ector(LineNumber);
		}

		[CompilerGenerated]
		public void Deconstruct(out int LineNumber, out float Seconds)
		{
			LineNumber = base.LineNumber;
			Seconds = this.Seconds;
		}
	}

	/// <summary>
	/// `endturn`: end the player's turn.
	/// </summary>
	public sealed record EndTurn : ScenarioStatement
	{
		/// <summary>
		/// `endturn`: end the player's turn.
		/// </summary>
		public EndTurn(int LineNumber)
			: base(LineNumber)
		{
		}

		[CompilerGenerated]
		public void Deconstruct(out int LineNumber)
		{
			LineNumber = base.LineNumber;
		}
	}

	/// <summary>
	/// `start-run`: leave the main menu phase and start the run.
	/// </summary>
	public sealed record StartRun : ScenarioStatement
	{
		/// <summary>
		/// `start-run`: leave the main menu phase and start the run.
		/// </summary>
		public StartRun(int LineNumber)
			: base(LineNumber)
		{
		}

		[CompilerGenerated]
		public void Deconstruct(out int LineNumber)
		{
			LineNumber = base.LineNumber;
		}
	}

	/// <summary>
	/// `press &lt;action&gt;`: press and release an input action through the engine's input path.
	/// </summary>
	public sealed record Press : ScenarioStatement
	{
		public string Action { get; init; }

		/// <summary>
		/// `press &lt;action&gt;`: press and release an input action through the engine's input path.
		/// </summary>
		public Press(int LineNumber, string Action)
		{
			this.Action = Action;
			base._002Ector(LineNumber);
		}

		[CompilerGenerated]
		public void Deconstruct(out int LineNumber, out string Action)
		{
			LineNumber = base.LineNumber;
			Action = this.Action;
		}
	}

	/// <summary>
	/// `expect modal &lt;TypeName|none&gt;`: fail unless <c>NModalContainer.OpenModal</c> is of that type, or unset
	/// when <paramref name="TypeName" /> is null.
	/// </summary>
	public sealed record ExpectModal : ScenarioStatement
	{
		public string? TypeName { get; init; }

		/// <summary>
		/// `expect modal &lt;TypeName|none&gt;`: fail unless <c>NModalContainer.OpenModal</c> is of that type, or unset
		/// when <paramref name="TypeName" /> is null.
		/// </summary>
		public ExpectModal(int LineNumber, string? TypeName)
		{
			this.TypeName = TypeName;
			base._002Ector(LineNumber);
		}

		[CompilerGenerated]
		public void Deconstruct(out int LineNumber, out string? TypeName)
		{
			LineNumber = base.LineNumber;
			TypeName = this.TypeName;
		}
	}

	/// <summary>
	/// `expect hotkeys-free`: fail if any screen is registered as blocking with <c>NHotkeyManager</c>.
	/// </summary>
	public sealed record ExpectHotkeysFree : ScenarioStatement
	{
		/// <summary>
		/// `expect hotkeys-free`: fail if any screen is registered as blocking with <c>NHotkeyManager</c>.
		/// </summary>
		public ExpectHotkeysFree(int LineNumber)
			: base(LineNumber)
		{
		}

		[CompilerGenerated]
		public void Deconstruct(out int LineNumber)
		{
			LineNumber = base.LineNumber;
		}
	}

	/// <summary>
	/// `drop`: the owner leaves the run and stays on its main menu. When the owner is the host, the session ends
	/// for everyone.
	/// </summary>
	public sealed record Drop : ScenarioStatement
	{
		/// <summary>
		/// `drop`: the owner leaves the run and stays on its main menu. When the owner is the host, the session ends
		/// for everyone.
		/// </summary>
		public Drop(int LineNumber)
			: base(LineNumber)
		{
		}

		[CompilerGenerated]
		public void Deconstruct(out int LineNumber)
		{
			LineNumber = base.LineNumber;
		}
	}

	/// <summary>
	/// `hold`: the owner, a client, stops taking in game messages from the host. They queue up in arrival order.
	/// </summary>
	public sealed record Hold : ScenarioStatement
	{
		/// <summary>
		/// `hold`: the owner, a client, stops taking in game messages from the host. They queue up in arrival order.
		/// </summary>
		public Hold(int LineNumber)
			: base(LineNumber)
		{
		}

		[CompilerGenerated]
		public void Deconstruct(out int LineNumber)
		{
			LineNumber = base.LineNumber;
		}
	}

	/// <summary>
	/// `release`: the owner takes in everything that queued up since its `hold`, back to back, and the line is
	/// finished when every action sent in the meantime has executed on it.
	/// </summary>
	public sealed record Release : ScenarioStatement
	{
		/// <summary>
		/// `release`: the owner takes in everything that queued up since its `hold`, back to back, and the line is
		/// finished when every action sent in the meantime has executed on it.
		/// </summary>
		public Release(int LineNumber)
			: base(LineNumber)
		{
		}

		[CompilerGenerated]
		public void Deconstruct(out int LineNumber)
		{
			LineNumber = base.LineNumber;
		}
	}

	/// <summary>
	/// `crash`: the owner's process ends at once, with no disconnect sent. The other side finds out the way it
	/// would for a crashed game or a cut cable. The owner takes no further part in the script.
	/// </summary>
	public sealed record Crash : ScenarioStatement
	{
		/// <summary>
		/// `crash`: the owner's process ends at once, with no disconnect sent. The other side finds out the way it
		/// would for a crashed game or a cut cable. The owner takes no further part in the script.
		/// </summary>
		public Crash(int LineNumber)
			: base(LineNumber)
		{
		}

		[CompilerGenerated]
		public void Deconstruct(out int LineNumber)
		{
			LineNumber = base.LineNumber;
		}
	}

	/// <summary>
	/// `reload`: the host returns to the menu and hosts its multiplayer save, every other peer joins the loaded
	/// lobby, and the run resumes from its last save. Owned by every peer that is still running.
	/// </summary>
	public sealed record Reload : ScenarioStatement
	{
		/// <summary>
		/// `reload`: the host returns to the menu and hosts its multiplayer save, every other peer joins the loaded
		/// lobby, and the run resumes from its last save. Owned by every peer that is still running.
		/// </summary>
		public Reload(int LineNumber)
			: base(LineNumber)
		{
		}

		[CompilerGenerated]
		public void Deconstruct(out int LineNumber)
		{
			LineNumber = base.LineNumber;
		}
	}

	/// <summary>
	/// `wait peer-left &lt;peer&gt;`: until the owner's run no longer lists that peer as connected.
	/// </summary>
	public sealed record WaitForPeerLeft : ScenarioStatement
	{
		public int PeerIndex { get; init; }

		/// <summary>
		/// `wait peer-left &lt;peer&gt;`: until the owner's run no longer lists that peer as connected.
		/// </summary>
		public WaitForPeerLeft(int LineNumber, int PeerIndex)
		{
			this.PeerIndex = PeerIndex;
			base._002Ector(LineNumber);
		}

		[CompilerGenerated]
		public void Deconstruct(out int LineNumber, out int PeerIndex)
		{
			LineNumber = base.LineNumber;
			PeerIndex = this.PeerIndex;
		}
	}

	/// <summary>
	/// `together` ... `end`: lines that start at the same step with no order between them, at most one per peer.
	/// Multiplayer only.
	/// </summary>
	public sealed record Together : ScenarioStatement
	{
		public IReadOnlyList<ScenarioStatement> Lines { get; init; }

		/// <summary>
		/// `together` ... `end`: lines that start at the same step with no order between them, at most one per peer.
		/// Multiplayer only.
		/// </summary>
		public Together(int LineNumber, IReadOnlyList<ScenarioStatement> Lines)
		{
			this.Lines = Lines;
			base._002Ector(LineNumber);
		}

		[CompilerGenerated]
		public void Deconstruct(out int LineNumber, out IReadOnlyList<ScenarioStatement> Lines)
		{
			LineNumber = base.LineNumber;
			Lines = this.Lines;
		}
	}

	/// <summary>
	/// `expect in-sync`: every connected peer reaches the same point in the action stream and holds the same run
	/// state. Multiplayer only.
	/// </summary>
	public sealed record ExpectInSync : ScenarioStatement
	{
		/// <summary>
		/// `expect in-sync`: every connected peer reaches the same point in the action stream and holds the same run
		/// state. Multiplayer only.
		/// </summary>
		public ExpectInSync(int LineNumber)
			: base(LineNumber)
		{
		}

		[CompilerGenerated]
		public void Deconstruct(out int LineNumber)
		{
			LineNumber = base.LineNumber;
		}
	}

	/// <summary>
	/// 1-based line in the source file, used for every failure message.
	/// </summary>
	public int LineNumber { get; }

	/// <summary>
	/// The peers that execute this line in a multiplayer script. Empty in a singleplayer one.
	/// </summary>
	public ScenarioPeerSet Owners { get; init; }

	/// <summary>
	/// The peers connected to each other when this line runs, as the script itself determines it. Empty in a
	/// singleplayer script.
	/// </summary>
	public ScenarioPeerSet Connected { get; init; }

	/// <summary>
	/// The peers that are holding back incoming game messages when this line runs. They are connected, but a line
	/// that sends an action cannot wait for it to execute on them.
	/// </summary>
	public ScenarioPeerSet Held { get; init; }

	private protected ScenarioStatement(int lineNumber)
	{
		LineNumber = lineNumber;
	}
}
