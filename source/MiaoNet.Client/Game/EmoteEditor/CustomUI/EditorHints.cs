using Microsoft.Xna.Framework.Input;
using static Celeste.Mod.MiaoNet.EditorStrings;

namespace Celeste.Mod.MiaoNet;

internal sealed class EditorHints
{
    private readonly Bounce back = new();
    private readonly Bounce confirm = new();
    private readonly Bounce region = new();
    private readonly Bounce play = new();
    private readonly Hint[] basic;
    private readonly Hint[] typing;
    private readonly Hint[] picker;
    private readonly Hint[] editor;
    private readonly Hint[] controller;

    public EditorHints(Entity owner)
    {
        owner.Add(back.Wiggle, confirm.Wiggle, region.Wiggle, play.Wiggle);
        basic = [new(Local("back"), Input.MenuCancel, back), new(Dialog.Clean("ui_confirm"), Input.MenuConfirm, confirm)];
        typing = [new(Local("back"), Keys.Escape, back), new(Local("done"), Keys.Enter, confirm)];
        picker = [.. basic, new(Local("region"), Keys.Tab, region)];
        editor = [.. picker, new(Local("play"), Keys.P, play)];
        controller = [.. picker, new(Local("play"), Input.MenuJournal, play)];
    }

    public void Press(EditorCommand command, bool typing, float time)
    {
        var hint = command switch
        {
            EditorCommand.Cancel when typing && MInput.Keyboard.Pressed(Keys.Enter) => confirm,
            EditorCommand.Cancel => back,
            EditorCommand.Confirm => confirm,
            EditorCommand.Next or EditorCommand.Previous => region,
            EditorCommand.Play => play,
            _ => null
        };
        hint?.Press(time);
    }

    public void RenderBasic() => Draw(basic);
    public void RenderText() => Draw(typing);
    public void RenderPicker() => Draw(picker);
    public void RenderEditor() => Draw(Input.GuiInputController() ? controller : editor);

    private static void Draw(ReadOnlySpan<Hint> hints)
    {
        var area = EditorLayout.Hints;
        float width = 0;
        foreach (var hint in hints)
            width += hint.Width;
        float scale = Math.Min(EditorLayout.HintScale, (area.Width - EditorLayout.HintGap * (hints.Length - 1)) / width);
        Vector2 position = new(area.Right, area.Center.Y);
        foreach (var hint in hints)
        {
            hint.Render(position, scale);
            position.X -= hint.Width * scale + EditorLayout.HintGap;
        }
    }

    private sealed class Bounce
    {
        public Wiggler Wiggle { get; } = Wiggler.Create(0.4f, 4f);
        private float nextPress;

        public Bounce()
        {
            Wiggle.UseRawDeltaTime = true;
        }

        public void Press(float time)
        {
            if (time < nextPress)
                return;
            Wiggle.Start();
            nextPress = time + 0.5f;
        }
    }

    private sealed class Hint
    {
        private readonly Bounce bounce;
        private readonly string label;
        private readonly VirtualButton? button;
        private readonly MTexture? key;
        private readonly float textWidth;
        public float Width => button is null ? textWidth + 8f + key!.Width : ButtonUI.Width(label, button);

        public Hint(string label, VirtualButton button, Bounce bounce)
        {
            this.bounce = bounce;
            this.label = label;
            this.button = button;
        }

        public Hint(string label, Keys key, Bounce bounce)
        {
            this.bounce = bounce;
            this.label = label;
            this.key = Input.GuiKey(key);
            textWidth = ActiveFont.Measure(label).X;
        }

        public void Render(Vector2 position, float scale)
        {
            float wiggle = bounce.Wiggle.Value * 0.05f;
            if (button is not null)
            {
                ButtonUI.Render(position, label, button, scale, 1f, wiggle);
                return;
            }
            position.X += Width * wiggle / 2f;
            scale += wiggle;
            key!.Draw(position, new Vector2(key.Width, key.Height / 2f), Color.White, scale);
            position.X -= (key.Width + 8f) * scale;
            ActiveFont.DrawOutline(label, position, new Vector2(1f, 0.5f), Vector2.One * scale, Color.White, 2f, Color.Black);
        }
    }
}
