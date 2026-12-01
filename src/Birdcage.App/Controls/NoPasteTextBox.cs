using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Birdcage.App.Controls;

/// <summary>
/// TextBox that blocks Ctrl+V, Shift+Insert, context-menu Paste, and drag-and-drop,
/// firing PasteAttempted and playing a warning beep whenever the user tries to cheat.
/// </summary>
public sealed class NoPasteTextBox : System.Windows.Controls.TextBox
{
    public event Action? PasteAttempted;

    public NoPasteTextBox()
    {
        // Suppress default right-click context menu (Paste / Cut / etc.)
        ContextMenu = null;
        AllowDrop = true; // Keep true so we actively intercept & roast drag-drop attempts

        System.Windows.DataObject.AddPastingHandler(this, OnPasting);
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Paste, OnPasteCommand, OnCanExecutePaste));
    }

    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        if ((modifiers.HasFlag(ModifierKeys.Control) && e.Key == Key.V)
            || (modifiers.HasFlag(ModifierKeys.Shift) && e.Key == Key.Insert))
        {
            TriggerPasteRoast();
            e.Handled = true;
            return;
        }

        base.OnPreviewKeyDown(e);
    }

    protected override void OnPreviewDragEnter(System.Windows.DragEventArgs e)
    {
        TriggerPasteRoast();
        e.Effects = System.Windows.DragDropEffects.None;
        e.Handled = true;
    }

    protected override void OnPreviewDragOver(System.Windows.DragEventArgs e)
    {
        e.Effects = System.Windows.DragDropEffects.None;
        e.Handled = true;
    }

    protected override void OnPreviewDrop(System.Windows.DragEventArgs e)
    {
        TriggerPasteRoast();
        e.Effects = System.Windows.DragDropEffects.None;
        e.Handled = true;
    }

    private void OnPasting(object sender, DataObjectPastingEventArgs e)
    {
        e.CancelCommand();
        e.Handled = true;
        TriggerPasteRoast();
    }

    private void OnCanExecutePaste(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = true;
        e.Handled = true;
    }

    private void OnPasteCommand(object sender, ExecutedRoutedEventArgs e)
    {
        e.Handled = true;
        TriggerPasteRoast();
    }

    private void TriggerPasteRoast()
    {
        NativeMethods.BeepWarning();
        PasteAttempted?.Invoke();
    }
}
