using System.Text;
using Celeste.Mod.UI;
using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.MiaoNet;

internal static class OobeParagraphLayout
{
    internal const float ParagraphScale = 0.6f;

    internal readonly struct InlineInput
    {
        internal InlineInput(MTexture? icon, string? name)
        {
            Icon = icon;
            Name = name;
        }

        internal MTexture? Icon { get; }
        internal string? Name { get; }
    }

    internal readonly struct Atom
    {
        internal Atom(string? text, MTexture? icon)
        {
            Text = text;
            Icon = icon;
        }

        internal string? Text { get; }
        internal MTexture? Icon { get; }
    }

    internal const char InputPlaceholder = '|';

    internal static List<List<Atom>> BuildLines(string text, IReadOnlyList<InlineInput> inputs)
    {
        string[] paragraphs = text.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');
        var lines = new List<List<Atom>>(paragraphs.Length);
        int used = 0;

        foreach (string paragraph in paragraphs)
        {
            string[] parts = paragraph.Trim().Split(InputPlaceholder);
            var line = new List<Atom>();
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0)
                {
                    if (used < inputs.Count)
                        AddInputAtoms(line, inputs[used]);

                    used++;
                }

                if (parts[i].Length > 0)
                    line.Add(new Atom(parts[i], null));
            }

            lines.Add(line);
        }

        while (lines.Count > 1 && lines[^1].Count == 0)
            lines.RemoveAt(lines.Count - 1);

        if (used != inputs.Count)
        {
            string sample = text.Length > 40 ? text[..40] + "..." : text;
            Logger.Warn(
                LT.MiaoNetOobe,
                $"Explanation \"{sample}\" has {used} inline input places but {inputs.Count} inputs were given."
            );
        }

        return lines;
    }

    private static void AddInputAtoms(List<Atom> atoms, InlineInput input)
    {
        if (input.Icon is not null)
        {
            atoms.Add(new Atom(null, input.Icon));
            return;
        }

        string name = input.Name ?? "?";
        if (name.Length > 0)
            atoms.Add(new Atom(name, null));
    }

    internal static float AtomsWidth(IReadOnlyList<Atom> atoms)
    {
        float width = 0f;
        foreach (Atom atom in atoms)
            width += atom.Icon is not null
                ? atom.Icon.Width * ParagraphScale
                : MiaoNetFont.Measure(atom.Text ?? string.Empty).X * ParagraphScale;
        return width;
    }

    /// <summary>
    /// The height of one line: tall enough for the text and any input icons inside it.
    /// </summary>
    internal static float AtomsHeight(IReadOnlyList<Atom> atoms)
    {
        float height = MiaoNetFont.ENZhsLineHeight * ParagraphScale;

        foreach (Atom atom in atoms)
        {
            if (atom.Icon is not null)
                height = Math.Max(height, atom.Icon.Height * ParagraphScale);
        }

        return height;
    }

    internal static float LinesHeight(List<List<Atom>> lines)
    {
        float height = 0f;
        foreach (List<Atom> line in lines)
            height += AtomsHeight(line);
        return height;
    }

    /// <summary>
    /// Draws one line as gray text with a black outline and inline input icons.
    /// </summary>
    internal static void DrawAtoms(IReadOnlyList<Atom> atoms, Vector2 position, float alpha)
    {
        float x = position.X;

        foreach (Atom atom in atoms)
        {
            if (atom.Icon is not null)
            {
                atom.Icon.DrawJustified(
                    new Vector2(x, position.Y), new Vector2(0f, 0.5f), Color.White * alpha, ParagraphScale
                );
                x += atom.Icon.Width * ParagraphScale;
                continue;
            }

            string text = atom.Text ?? string.Empty;
            MiaoNetFont.DrawOutline(
                text, new Vector2(x, position.Y), new Vector2(0f, 0.5f), Vector2.One * ParagraphScale,
                Color.Gray * alpha
            );
            x += MiaoNetFont.Measure(text).X * ParagraphScale;
        }
    }

    /// <summary>
    /// The inline icon of a button the game knows about, or the name of that button when the game
    /// has no icon for it.
    /// </summary>
    internal static InlineInput InputButton(VirtualButton button)
    {
        bool controller = Input.GuiInputController(Input.PrefixMode.Latest);
        MTexture? icon = controller
            ? Input.GuiButton(button, Input.PrefixMode.Attached, null)
            : Input.GuiKey(Input.FirstKey(button), null);

        if (icon is not null)
            return new InlineInput(icon, null);

        return controller
            ? new InlineInput(null, SpacedName(Input.FirstButton(button).ToString()))
            : new InlineInput(null, KeyName(Input.FirstKey(button)));
    }

    internal static InlineInput InputButton(ButtonBinding binding)
    {
        VirtualButton? button = binding.Button;
        if (button is not null)
            return InputButton(button);

        return binding.Keys.Count > 0 ? InputKey(binding.Keys[0]) : new InlineInput(null, "?");
    }

    internal static InlineInput InputKey(Keys key)
    {
        MTexture? icon = Input.GuiKey(key, null);
        return icon is null ? new InlineInput(null, KeyName(key)) : new InlineInput(icon, null);
    }

    internal static InlineInput InputMouse(MInput.MouseData.MouseButtons button)
    {
        MTexture? icon = Input.GuiMouseButton(button, Input.PrefixMode.Latest, null);
        return icon is null ? new InlineInput(null, SpacedName(button.ToString())) : new InlineInput(icon, null);
    }

    internal static string KeyName(Keys key) => SpacedName(key.ToString());

    /// <summary>
    /// Turns a key or button name into the name the options menu shows, like "Page Up".
    /// </summary>
    internal static string SpacedName(string name)
    {
        var builder = new StringBuilder(name.Length + 4);
        for (int i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]))
                builder.Append(' ');
            builder.Append(name[i]);
        }

        return builder.ToString();
    }

}
