using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.TestSupport;

namespace MegaCrit.Sts2.Core.Nodes.Debug;

public partial class NDevConsole : Panel
{
	public static readonly string assetPath = SceneHelper.GetScenePath("debug/dev_console");

	private static NDevConsole? _instance;

	private RichTextLabel _outputBuffer;

	private RichTextLabel _tabBuffer;

	private Control _inputContainer;

	private LineEdit _inputBuffer;

	private Label _promptLabel;

	private Label _ghostTextLabel;

	private bool _isFullscreen;

	private MegaCrit.Sts2.Core.DevConsole.DevConsole _devConsole;

	private const float _inputBufferSizeY = 40f;

	private readonly TabCompletionState _tabCompletion = new TabCompletionState();

	private string _yankBuffer = string.Empty;

	private string _symbolPrompt = ">";

	private string _symbolWarning = "[!]";

	private string _symbolUp = "^";

	private string _symbolDown = "v";

	public static NDevConsole Instance => _instance ?? throw new InvalidOperationException("Dev console used before being created.");

	/// <summary>
	/// True if the dev console exists and is currently shown. Safe to call before the console is
	/// created (e.g. hotkeys pressed very early in initialization, or in TestMode where the console
	/// is never instantiated), unlike <see cref="P:MegaCrit.Sts2.Core.Nodes.Debug.NDevConsole.Instance" /> which throws when absent.
	/// </summary>
	public static bool IsConsoleVisible => _instance?.Visible ?? false;

	/// <summary>
	/// The console if one was ever created, or null. Use this over <see cref="P:MegaCrit.Sts2.Core.Nodes.Debug.NDevConsole.Instance" /> from code
	/// that can also run without a console node, such as a scenario run, where the throw would be a
	/// failure of the caller rather than of the console.
	/// </summary>
	public static NDevConsole? InstanceOrNull => _instance;

	/// <summary>
	/// Raised on every peer after a networked command ran here, with the command text and what it returned. The
	/// result is otherwise only printed to this machine's console, so nothing else can tell a command that failed
	/// from one that worked.
	/// </summary>
	public event Action<string, CmdResult>? NetCommandProcessed;

	public static CanvasLayer? Create()
	{
		if (TestMode.IsOn)
		{
			return null;
		}
		return PreloadManager.Cache.GetScene(assetPath).Instantiate<CanvasLayer>(PackedScene.GenEditState.Disabled);
	}

	public override void _EnterTree()
	{
		if (TestMode.IsOn)
		{
			this.QueueFreeSafely();
		}
		else if (_instance != null)
		{
			this.QueueFreeSafely();
		}
		else
		{
			_instance = this;
		}
	}

	public override void _Ready()
	{
		_outputBuffer = GetNode<RichTextLabel>("OutputContainer/OutputBuffer");
		_tabBuffer = GetNode<RichTextLabel>("OutputContainer/TabBuffer");
		_inputContainer = GetNode<Control>("InputContainer");
		_inputBuffer = GetNode<LineEdit>("InputContainer/InputBufferContainer/InputBuffer");
		_promptLabel = GetNode<Label>("InputContainer/PromptLabel");
		_ghostTextLabel = GetNode<Label>("InputContainer/InputBufferContainer/GhostText");
		HideConsole();
		MakeHalfScreen();
		DisableTabBuffer();
		HideGhostText();
		_inputBuffer.CaretBlink = true;
		Font themeFont = _promptLabel.GetThemeFont(ThemeConstants.Label.Font);
		if (themeFont.HasChar(10140L))
		{
			_symbolPrompt = "➜";
		}
		if (themeFont.HasChar(9888L))
		{
			_symbolWarning = "⚠";
		}
		if (themeFont.HasChar(8593L))
		{
			_symbolUp = "↑";
		}
		if (themeFont.HasChar(8595L))
		{
			_symbolDown = "↓";
		}
		UpdatePromptStyle();
		_inputBuffer.TextChanged += OnInputTextChanged;
		PrintUsage();
		PlatformBranch platformBranch = PlatformUtil.GetPlatformBranch();
		bool shouldAllowDebugCommands = OS.HasFeature("editor") || TestMode.IsOn || ModManager.IsRunningModded() || platformBranch == PlatformBranch.None || platformBranch == PlatformBranch.PrivateBeta || platformBranch == PlatformBranch.DevTest || SaveManager.Instance.SettingsSave.FullConsole;
		_devConsole = new MegaCrit.Sts2.Core.DevConsole.DevConsole(shouldAllowDebugCommands);
	}

	public override void _ExitTree()
	{
		if (TestMode.IsOff)
		{
			_inputBuffer.TextChanged -= OnInputTextChanged;
		}
		base._ExitTree();
	}

	private void PrintUsage()
	{
		_outputBuffer.Text += "[color=#888888]Use 'F11' to toggle console fullscreen. Press 'up arrow' to use the last command. You can autocomplete commands with 'tab'.[/color]";
		_outputBuffer.Text += "\n\n";
	}

	public override void _Input(InputEvent inputEvent)
	{
		if (!(inputEvent is InputEventKey { Pressed: not false, Keycode: var keycode } inputEventKey))
		{
			return;
		}
		bool flag;
		switch (keycode)
		{
		case Key.Apostrophe:
		case Key.Asterisk:
		case Key.Asciicircum:
		case Key.Quoteleft:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag || (inputEventKey.IsShiftPressed() && inputEventKey.Keycode == Key.Key8))
		{
			if (base.Visible)
			{
				HideConsole();
			}
			else
			{
				Control control = GetViewport().GuiGetFocusOwner();
				if ((!(control is TextEdit) && !(control is LineEdit)) || 1 == 0)
				{
					ShowConsole();
				}
			}
		}
		if (!base.Visible)
		{
			return;
		}
		if (inputEventKey.Keycode == Key.Escape)
		{
			if (_tabCompletion.InSelectionMode)
			{
				ExitSelectionMode();
			}
			else
			{
				HideConsole();
			}
		}
		else if (inputEventKey.Keycode == Key.F11)
		{
			OnToggleMaximizeButtonPressed();
		}
		else if (inputEventKey.Keycode == Key.Tab)
		{
			if (_tabCompletion.InSelectionMode)
			{
				NavigateSelection(1);
			}
			else
			{
				AutocompleteCommand();
			}
		}
		else if (inputEventKey.Keycode == Key.Up)
		{
			if (_tabCompletion.InSelectionMode)
			{
				NavigateSelection(-1);
			}
			else if (_devConsole.historyIndex < _devConsole.history.Count)
			{
				_tabCompletion.ProgrammaticTextChange = true;
				string text = _devConsole.history[_devConsole.historyIndex];
				_inputBuffer.Text = text;
				if (_devConsole.historyIndex < _devConsole.history.Count - 1)
				{
					_devConsole.historyIndex++;
					while (_devConsole.historyIndex < _devConsole.history.Count - 1 && _devConsole.history[_devConsole.historyIndex] == text)
					{
						_devConsole.historyIndex++;
					}
				}
				MoveInputCursorToEndOfLine();
			}
			GetViewport().SetInputAsHandled();
		}
		else if (inputEventKey.Keycode == Key.Down)
		{
			if (_tabCompletion.InSelectionMode)
			{
				NavigateSelection(1);
			}
			else if (_devConsole.historyIndex < _devConsole.history.Count)
			{
				_tabCompletion.ProgrammaticTextChange = true;
				string text2 = _devConsole.history[_devConsole.historyIndex];
				_inputBuffer.Text = text2;
				if (_devConsole.historyIndex > 0)
				{
					_devConsole.historyIndex--;
					while (_devConsole.historyIndex > 0 && _devConsole.history[_devConsole.historyIndex] == text2)
					{
						_devConsole.historyIndex--;
					}
				}
				MoveInputCursorToEndOfLine();
			}
			GetViewport().SetInputAsHandled();
		}
		else if (inputEventKey.Keycode == Key.Enter)
		{
			if (_tabCompletion.InSelectionMode)
			{
				AcceptSelection();
			}
			else
			{
				ProcessCommand();
			}
		}
		else if (inputEventKey.IsCtrlPressed())
		{
			HandleReadlineKeybinding(inputEventKey);
		}
	}

	private void HandleReadlineKeybinding(InputEventKey keyEvent)
	{
		Key keycode = keyEvent.Keycode;
		if (keycode <= Key.K)
		{
			Key num = keycode - 65;
			if ((ulong)num <= 4uL)
			{
				switch (num)
				{
				case Key.None:
					GetViewport().SetInputAsHandled();
					_inputBuffer.CaretColumn = 0;
					_inputBuffer.CallDeferred(LineEdit.MethodName.Deselect);
					return;
				case (Key)4L:
					GetViewport().SetInputAsHandled();
					MoveInputCursorToEndOfLine();
					return;
				case (Key)2L:
					GetViewport().SetInputAsHandled();
					_inputBuffer.Text = string.Empty;
					ExitSelectionMode();
					return;
				case (Key)3L:
					GetViewport().SetInputAsHandled();
					HideConsole();
					return;
				case (Key)1L:
					return;
				}
			}
			if (keycode == Key.K)
			{
				GetViewport().SetInputAsHandled();
				KillToEndOfLine();
			}
		}
		else if (keycode != Key.L)
		{
			Key num2 = keycode - 85;
			if ((ulong)num2 <= 4uL)
			{
				switch (num2)
				{
				case (Key)2L:
					GetViewport().SetInputAsHandled();
					DeleteWordBackward();
					break;
				case Key.None:
					GetViewport().SetInputAsHandled();
					_yankBuffer = _inputBuffer.Text;
					_inputBuffer.Text = string.Empty;
					ExitSelectionMode();
					break;
				case (Key)4L:
					GetViewport().SetInputAsHandled();
					Yank();
					break;
				case (Key)1L:
				case (Key)3L:
					break;
				}
			}
		}
		else
		{
			GetViewport().SetInputAsHandled();
			_outputBuffer.Text = string.Empty;
		}
	}

	private void DeleteWordBackward()
	{
		string text = _inputBuffer.Text;
		int caretColumn = _inputBuffer.CaretColumn;
		if (caretColumn != 0 && !string.IsNullOrEmpty(text))
		{
			int num = caretColumn - 1;
			while (num >= 0 && char.IsWhiteSpace(text[num]))
			{
				num--;
			}
			while (num >= 0 && !char.IsWhiteSpace(text[num]))
			{
				num--;
			}
			num++;
			_yankBuffer = text.Substring(num, caretColumn - num);
			string text2 = text.Substring(0, num) + text.Substring(caretColumn);
			_tabCompletion.ProgrammaticTextChange = true;
			_inputBuffer.Text = text2;
			_inputBuffer.CaretColumn = num;
		}
	}

	private void KillToEndOfLine()
	{
		string text = _inputBuffer.Text;
		int caretColumn = _inputBuffer.CaretColumn;
		if (caretColumn < text.Length)
		{
			_yankBuffer = text.Substring(caretColumn);
			string text2 = text.Substring(0, caretColumn);
			_tabCompletion.ProgrammaticTextChange = true;
			_inputBuffer.Text = text2;
			_inputBuffer.CaretColumn = caretColumn;
		}
	}

	private void Yank()
	{
		if (!string.IsNullOrEmpty(_yankBuffer))
		{
			string text = _inputBuffer.Text;
			int caretColumn = _inputBuffer.CaretColumn;
			string text2 = text.Insert(caretColumn, _yankBuffer);
			_tabCompletion.ProgrammaticTextChange = true;
			_inputBuffer.Text = text2;
			_inputBuffer.CaretColumn = caretColumn + _yankBuffer.Length;
		}
	}

	private void EnableTabBuffer()
	{
		_outputBuffer.Visible = false;
		_tabBuffer.Visible = true;
	}

	private void DisableTabBuffer()
	{
		_outputBuffer.Visible = true;
		_tabBuffer.Visible = false;
	}

	public void SetBackgroundColor(Color color)
	{
		base.Modulate = color;
	}

	private void HideGhostText()
	{
		_ghostTextLabel.Visible = false;
		_ghostTextLabel.Text = string.Empty;
	}

	private void ShowGhostText(string ghostText)
	{
		_ghostTextLabel.Text = ghostText;
		_ghostTextLabel.Visible = true;
	}

	private void UpdateGhostText()
	{
		if (_tabCompletion.InSelectionMode)
		{
			HideGhostText();
			return;
		}
		string text = _inputBuffer.Text;
		if (string.IsNullOrWhiteSpace(text))
		{
			HideGhostText();
			return;
		}
		CompletionResult completionResults = _devConsole.GetCompletionResults(text);
		string text2 = MegaCrit.Sts2.Core.DevConsole.DevConsole.CalculateGhostText(text, completionResults);
		if (text2 != null)
		{
			ShowGhostText(text2);
		}
		else
		{
			HideGhostText();
		}
	}

	private void AutocompleteCommand()
	{
		string text = _inputBuffer.Text;
		CompletionResult completionResults = _devConsole.GetCompletionResults(text);
		_tabCompletion.LastCompletionResult = completionResults;
		if (string.IsNullOrWhiteSpace(text) && completionResults.Candidates.Count == 0)
		{
			completionResults = _devConsole.GetCompletionResults("");
			_tabCompletion.LastCompletionResult = completionResults;
		}
		if (completionResults.Candidates.Count == 0)
		{
			ExitSelectionMode();
		}
		else if (completionResults.Candidates.Count == 1)
		{
			_tabCompletion.ProgrammaticTextChange = true;
			_inputBuffer.Text = completionResults.CommonPrefix;
			MoveInputCursorToEndOfLine();
			ExitSelectionMode();
		}
		else
		{
			_tabCompletion.CompletionCandidates.Clear();
			_tabCompletion.CompletionCandidates.AddRange(completionResults.Candidates);
			_tabCompletion.InSelectionMode = true;
			_tabCompletion.SelectionIndex = 0;
			HideGhostText();
			RenderSelectionMenu();
			MoveInputCursorToEndOfLine();
		}
	}

	private void RenderSelectionMenu()
	{
		if (!_tabCompletion.InSelectionMode || _tabCompletion.CompletionCandidates.Count == 0)
		{
			return;
		}
		List<string> list = new List<string>();
		list.Add(_tabCompletion.LastCompletionResult?.Type switch
		{
			CompletionType.Command => "Select command:", 
			CompletionType.Subcommand => "Select " + _tabCompletion.LastCompletionResult.ArgumentContext + " action:", 
			CompletionType.Argument => "Select " + _tabCompletion.LastCompletionResult.ArgumentContext + " argument:", 
			_ => "Select option:", 
		});
		list.Add("[color=gray]Tab/" + _symbolUp + _symbolDown + ": navigate, Enter: accept, Esc: cancel, Type to filter[/color]");
		list.Add("");
		int count = _tabCompletion.CompletionCandidates.Count;
		if (count <= 12)
		{
			for (int i = 0; i < count; i++)
			{
				AddCandidateToDisplay(list, i);
			}
		}
		else
		{
			int num = Math.Max(0, _tabCompletion.SelectionIndex - 6);
			int num2 = Math.Min(count, num + 12);
			if (num2 - num < 12)
			{
				num = Math.Max(0, num2 - 12);
			}
			if (num > 0)
			{
				list.Add($"[color=gray]{_symbolUp} {num} more above {_symbolUp}[/color]");
			}
			for (int j = num; j < num2; j++)
			{
				AddCandidateToDisplay(list, j);
			}
			if (num2 < count)
			{
				int value = count - num2;
				list.Add($"[color=gray]{_symbolDown} {value} more below {_symbolDown}[/color]");
			}
		}
		list.Add("");
		list.Add($"[color=gray]({_tabCompletion.CompletionCandidates.Count} matches)[/color]");
		_tabBuffer.Text = string.Join("\n", list);
		EnableTabBuffer();
	}

	private void AddCandidateToDisplay(List<string> displayLines, int index)
	{
		if (index >= 0 && index < _tabCompletion.CompletionCandidates.Count)
		{
			string text = _tabCompletion.CompletionCandidates[index];
			string item = ((index == _tabCompletion.SelectionIndex) ? $"[color=yellow]{_symbolPrompt} {text}[/color]" : ("  " + text));
			displayLines.Add(item);
		}
	}

	private void OnInputTextChanged(string newText)
	{
		bool programmaticTextChange = _tabCompletion.ProgrammaticTextChange;
		_tabCompletion.ProgrammaticTextChange = false;
		if (_tabCompletion.InSelectionMode && !programmaticTextChange)
		{
			CompletionResult completionResults = _devConsole.GetCompletionResults(newText);
			_tabCompletion.LastCompletionResult = completionResults;
			if (completionResults.Candidates.Count == 0)
			{
				ExitSelectionMode();
			}
			else if (completionResults.Candidates.Count == 1)
			{
				_tabCompletion.ProgrammaticTextChange = true;
				_inputBuffer.Text = completionResults.CommonPrefix;
				MoveInputCursorToEndOfLine();
				ExitSelectionMode();
			}
			else
			{
				_tabCompletion.CompletionCandidates.Clear();
				_tabCompletion.CompletionCandidates.AddRange(completionResults.Candidates);
				_tabCompletion.SelectionIndex = 0;
				RenderSelectionMenu();
			}
		}
		if (!programmaticTextChange)
		{
			UpdateGhostText();
		}
	}

	private void ExitSelectionMode()
	{
		_tabCompletion.Reset();
		_tabBuffer.Text = string.Empty;
		DisableTabBuffer();
		UpdateGhostText();
	}

	private void NavigateSelection(int direction)
	{
		if (_tabCompletion.InSelectionMode && _tabCompletion.CompletionCandidates.Count != 0)
		{
			_tabCompletion.SelectionIndex = (_tabCompletion.SelectionIndex + direction + _tabCompletion.CompletionCandidates.Count) % _tabCompletion.CompletionCandidates.Count;
			RenderSelectionMenu();
		}
	}

	private void AcceptSelection()
	{
		if (!_tabCompletion.InSelectionMode || _tabCompletion.SelectionIndex < 0 || _tabCompletion.SelectionIndex >= _tabCompletion.CompletionCandidates.Count)
		{
			return;
		}
		string text = _tabCompletion.CompletionCandidates[_tabCompletion.SelectionIndex];
		_tabCompletion.ProgrammaticTextChange = true;
		string text2 = _inputBuffer.Text;
		CompletionResult lastCompletionResult = _tabCompletion.LastCompletionResult;
		if (lastCompletionResult != null)
		{
			switch (lastCompletionResult.Type)
			{
			case CompletionType.Command:
				_inputBuffer.Text = text + " ";
				break;
			case CompletionType.Subcommand:
			case CompletionType.Argument:
			{
				string text3 = (text.Contains(' ') ? ("\"" + text + "\"") : text);
				if (text2.EndsWith(' '))
				{
					_inputBuffer.Text = lastCompletionResult.CommandPrefix + text3 + " ";
				}
				else
				{
					_inputBuffer.Text = lastCompletionResult.CommandPrefix + text3 + " ";
				}
				break;
			}
			}
		}
		else
		{
			string[] array = text2.Trim().Split(' ');
			string[] array2 = ((array.Length > 1) ? array.Take(array.Length - 1).ToArray() : Array.Empty<string>());
			string text4 = ((array2.Length != 0) ? (string.Join(" ", array2) + " ") : string.Empty);
			_inputBuffer.Text = text4 + text + " ";
		}
		MoveInputCursorToEndOfLine();
		ExitSelectionMode();
	}

	private void ProcessCommand()
	{
		if (string.IsNullOrWhiteSpace(_inputBuffer.Text))
		{
			return;
		}
		_outputBuffer.Text += $"[color=#00ff00]{_symbolPrompt}[/color] {_inputBuffer.Text}\n";
		if (_inputBuffer.Text.Trim().Equals("clear"))
		{
			_outputBuffer.Text = string.Empty;
			_inputBuffer.Text = string.Empty;
			return;
		}
		if (_inputBuffer.Text.Trim().Equals("exit"))
		{
			HideConsole();
			return;
		}
		Exception ex = null;
		CmdResult cmdResult;
		try
		{
			cmdResult = _devConsole.ProcessCommand(_inputBuffer.Text);
		}
		catch (Exception ex2)
		{
			cmdResult = new CmdResult(success: false, $"An exception occurred: {ex2}");
			ex = ex2;
		}
		if (cmdResult.success)
		{
			RichTextLabel outputBuffer = _outputBuffer;
			outputBuffer.Text = outputBuffer.Text + cmdResult.msg + "\n";
		}
		else
		{
			_outputBuffer.Text += $"[color=#ff5555]{_symbolWarning} {cmdResult.msg}[/color]\n";
		}
		_inputBuffer.Text = string.Empty;
		_tabBuffer.Text = string.Empty;
		DisableTabBuffer();
		HideGhostText();
		if (ex != null)
		{
			ExceptionDispatchInfo.Capture(ex).Throw();
		}
	}

	public Task ProcessNetCommand(Player? player, string netCommand)
	{
		Exception ex = null;
		CmdResult arg;
		try
		{
			arg = _devConsole.ProcessNetCommand(player, netCommand);
		}
		catch (Exception ex2)
		{
			arg = new CmdResult(success: false, $"An exception occurred: {ex2}");
			ex = ex2;
		}
		this.NetCommandProcessed?.Invoke(netCommand, arg);
		if (arg.success)
		{
			RichTextLabel outputBuffer = _outputBuffer;
			outputBuffer.Text = outputBuffer.Text + arg.msg + "\n";
		}
		else
		{
			_outputBuffer.Text += $"[color=#ff5555]{_symbolWarning} {arg.msg}[/color]\n";
		}
		if (ex != null)
		{
			ExceptionDispatchInfo.Capture(ex).Throw();
		}
		return arg.task ?? Task.CompletedTask;
	}

	public void ShowConsole()
	{
		base.Visible = true;
		_inputBuffer.CallDeferred(Control.MethodName.GrabFocus);
	}

	public void HideConsole()
	{
		base.Visible = false;
		GetViewport()?.GuiReleaseFocus();
	}

	public void MakeHalfScreen()
	{
		Vector2 size = GetViewportRect().Size;
		float num = size.Y * 0.5f;
		_inputContainer.SetSize(new Vector2(size.X, 40f));
		_inputContainer.Position = new Vector2(0f, num - 40f);
		_outputBuffer.SetSize(new Vector2(size.X, num));
		_tabBuffer.SetSize(new Vector2(size.X, num));
		SetSize(new Vector2(size.X, size.Y * 0.5f));
		_isFullscreen = false;
	}

	public void MakeFullScreen()
	{
		Vector2 size = GetViewportRect().Size;
		float y = size.Y;
		_inputContainer.SetSize(new Vector2(size.X, 40f));
		_inputContainer.Position = new Vector2(0f, y - 40f);
		_outputBuffer.SetSize(new Vector2(_outputBuffer.Size.X, y - 40f));
		_tabBuffer.SetSize(new Vector2(_outputBuffer.Size.X, y - 40f));
		SetSize(size);
		_isFullscreen = true;
	}

	private void OnToggleMaximizeButtonPressed()
	{
		if (!_isFullscreen)
		{
			MakeFullScreen();
		}
		else
		{
			MakeHalfScreen();
		}
	}

	public void MoveInputCursorToEndOfLine()
	{
		_inputBuffer.CaretColumn = _inputBuffer.Text.Length;
	}

	private void UpdatePromptStyle()
	{
		_promptLabel.Text = _symbolPrompt;
		_promptLabel.AddThemeColorOverride(ThemeConstants.Label.FontColor, new Color(0f, 0.831f, 1f));
		_promptLabel.AddThemeFontSizeOverride(ThemeConstants.Label.FontSize, 18);
	}

	public void AddChildToTree(Node node)
	{
		this.AddChildSafely(node);
	}
}
