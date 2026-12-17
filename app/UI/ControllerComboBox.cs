namespace GHelper.UI;

// For settings bound to SelectionChangeCommitted. WinForms does not commit
// programmatic SelectedIndex changes made by the controller navigation handler.
internal sealed class ControllerComboBox : RComboBox, IControllerChoice
{
    private (int Start, object? Original, object? Current)? pending;
    private bool closing;

    internal void BindPreset(object[] items, Action<int> commit)
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        Items.AddRange(items);
        SelectionChangeCommitted += (_, _) =>
        {
            if (SelectedIndex >= 0) commit(SelectedIndex);
        };
    }

    public void Preview(int index)
    {
        if (!Enabled || IsDisposed || index < 0 || index >= Items.Count || index == SelectedIndex) return;
        var (start,original,_) = pending ?? (SelectedIndex,SelectedItem,null);
        SelectedIndex = index;
        pending = (start,original,SelectedItem);
    }

    public void Finish(bool accept)
    {
        var change = pending;
        pending = null;
        closing = true;
        try { if (DroppedDown) DroppedDown = false; }
        finally { closing = false; }
        if (change is not { } edit || IsDisposed || !Enabled || SelectedIndex == edit.Start ||
            !Equals(SelectedItem, edit.Current)) return;
        if (!accept)
        {
            if (edit.Start == -1 || (edit.Start < Items.Count && Equals(Items[edit.Start],edit.Original)))
                SelectedIndex = edit.Start;
            return;
        }
        if (SelectedIndex >= 0) base.OnSelectionChangeCommitted(EventArgs.Empty);
    }

    protected override void OnSelectionChangeCommitted(EventArgs e)
    {
        pending = null;
        if (!closing) base.OnSelectionChangeCommitted(e);
    }

    protected override void OnDropDownClosed(EventArgs e)
    {
        pending = null;
        base.OnDropDownClosed(e);
    }
}
