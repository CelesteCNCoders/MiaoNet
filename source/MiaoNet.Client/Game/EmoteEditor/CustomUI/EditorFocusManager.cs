namespace Celeste.Mod.MiaoNet;

internal sealed class EditorFocusManager
{
    private readonly Wiggler selection = Wiggler.Create(0.25f, 3f);
    private EditorControl? focusedControl;
    private EditorControl? bouncingControl;
    private int focusedIndex;

    public bool UseMenuNavigation { get; }

    public EditorFocusManager(Entity owner, bool useMenuNavigation)
    {
        UseMenuNavigation = useMenuNavigation;
        selection.UseRawDeltaTime = true;
        owner.Add(selection);
    }

    public int BounceOffset(EditorControl control)
        => control == bouncingControl ? (int)MathF.Round(selection.Value * 8f) : 0;

    public void SetFocus(EditorControl? control)
    {
        if (focusedControl == control && focusedIndex == (control?.Index ?? 0))
            return;
        if (focusedControl is not null)
            focusedControl.Focused = false;
        bouncingControl = null;
        if (control is not null)
        {
            control.Focused = true;
            if (UseMenuNavigation)
            {
                var group = control.FocusGroup;
                bouncingControl = group is not null && (group != focusedControl?.FocusGroup || focusedIndex != control.Index) ? group : control;
                selection.Start();
            }
        }
        focusedControl = control;
        focusedIndex = control?.Index ?? 0;
    }
}
