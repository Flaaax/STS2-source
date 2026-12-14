using System;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Localization.Fonts;
using MegaCrit.Sts2.Core.Nodes;

namespace MegaCrit.Sts2.Core.AutoSlay.Scenarios;

/// <summary>
/// What every scenario runner needs around its script: a bounded wait for work the watchdog cannot see, the
/// failure path for a run that never got as far as a script, and the quit.
/// </summary>
internal static class ScenarioShell
{
	/// <summary>Fails a run that has not started executing a script, then quits.</summary>
	public static void FailBeforeStart(string reason)
	{
		try
		{
			ScenarioLog.Failed(reason);
		}
		finally
		{
			QuitGame(ScenarioExitCode.For(ScenarioOutcome.Failed));
			ScenarioLog.CloseLogFile();
		}
	}

	/// <summary>Bounds a task that runs outside the watchdog's reach.</summary>
	public static async Task WithTimeout(Task task, TimeSpan timeout, string what)
	{
		try
		{
			await task.WaitAsync(timeout);
		}
		catch (TimeoutException)
		{
			throw new DriverTimeoutException($"{what} did not complete within {timeout.TotalSeconds}s.");
		}
	}

	/// <inheritdoc cref="M:MegaCrit.Sts2.Core.AutoSlay.Scenarios.ScenarioShell.WithTimeout(System.Threading.Tasks.Task,System.TimeSpan,System.String)" />
	public static async Task<T> WithTimeout<T>(Task<T> task, TimeSpan timeout, string what)
	{
		try
		{
			return await task.WaitAsync(timeout);
		}
		catch (TimeoutException)
		{
			throw new DriverTimeoutException($"{what} did not complete within {timeout.TotalSeconds}s.");
		}
	}

	public static void QuitGame(int exitCode)
	{
		ScenarioLog.Info($"Quitting game with exit code {exitCode}");
		try
		{
			MegaLabel.DisposeCachedParagraph();
			MegaRichTextLabel.DisposeCachedParagraph();
			FontManager.ClearCache();
		}
		catch (Exception ex)
		{
			ScenarioLog.Error("Cache teardown failed", ex);
		}
		finally
		{
			SceneTree sceneTree = NGame.Instance?.GetTree() ?? (Engine.GetMainLoop() as SceneTree);
			if (sceneTree != null)
			{
				sceneTree.Quit(exitCode);
			}
			else
			{
				ScenarioLog.Error("No scene tree to quit through; exiting the process directly.");
				ScenarioLog.CloseLogFile();
				System.Environment.Exit(exitCode);
			}
		}
	}
}
