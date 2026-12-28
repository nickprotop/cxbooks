using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;

namespace Cxbooks.UI;

/// <summary>What to do with changes that are not saved.</summary>
public enum SaveAnswer { GoBack, Save, Discard }

/// <summary>Asks before changes are lost. Esc, like closing the window, goes back to them.</summary>
public static class SaveQuestion
{
    private const int Width = 48, Height = 8;

    public static Task<SaveAnswer> AskAsync(ConsoleWindowSystem system, Window parent)
    {
        var answer = new TaskCompletionSource<SaveAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        Window? window = null;
        ButtonControl Button(string text, SaveAnswer meaning)
        {
            var button = Controls.Button($" {text} ").WithName(text).Build();
            button.Click += (_, _) =>
            {
                answer.TrySetResult(meaning);
                window!.Close();
            };
            return button;
        }

        var save = Button("Save", SaveAnswer.Save);
        window = new WindowBuilder(system).WithTitle("Not saved yet").WithSize(Width, Height).Centered().AsModal().WithParent(parent)
            .WithBorderStyle(BorderStyle.Rounded).WithActiveBorderColor(Look.Amber).Resizable(false).Minimizable(false).Maximizable(false)
            .AddControl(Controls.Markup("Save the changes before closing?").WithMargin(2, 1, 2, 0).Build())
            .AddControl(Controls.Toolbar().Add(save).Add(Button("Discard", SaveAnswer.Discard)).Add(Button("Go back", SaveAnswer.GoBack))
                .WithSpacing(1).WithMargin(2, 0, 2, 1).StickyBottom().Build())
            .Build();
        window.PreviewKeyPressed += (_, e) =>
        {
            if (e.KeyInfo.Key != ConsoleKey.Escape) return;
            window.Close();
            e.Handled = true;
        };
        window.OnClosed += (_, _) => answer.TrySetResult(SaveAnswer.GoBack);
        system.AddWindow(window);
        window.FocusManager.SetFocus(save, FocusReason.Programmatic);
        return answer.Task;
    }
}
