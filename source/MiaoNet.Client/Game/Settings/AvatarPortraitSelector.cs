#if !USE_CELEMIAO_AUTH
using System.Collections.Generic;

namespace Celeste.Mod.MiaoNet;

internal sealed class AvatarPortraitSelector
{
    private readonly SortedDictionary<string, SortedDictionary<string, SortedSet<string>>> portraits =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly TextMenu.Option<string> characterSlider = new("");
    private readonly TextMenu.Option<string> expressionSlider = new("");
    private readonly TextMenu.Option<string> frameSlider = new("");
    private readonly Action<string> saveSelection;

    public AvatarPortraitSelector(string startValue, Action<string> saveSelection)
    {
        this.saveSelection = saveSelection;
        foreach (string path in GFX.Portraits.Textures.Keys.Order(StringComparer.OrdinalIgnoreCase))
        {
            if (!TrySplitPortraitPath(path, out string character, out string expression, out string frame))
                continue;

            if (!portraits.TryGetValue(character, out var expressions))
                portraits.Add(character, expressions = new(StringComparer.OrdinalIgnoreCase));
            if (!expressions.TryGetValue(expression, out var frames))
                expressions.Add(expression, frames = new(StringComparer.OrdinalIgnoreCase));
            frames.Add(frame);
        }

        (string selectedCharacter, string selectedExpression, string selectedFrame) =
            TrySplitPortraitPath(startValue, out var startCharacter, out var startExpression, out var startFrame)
                && portraits.ContainsKey(startCharacter)
                && portraits[startCharacter].ContainsKey(startExpression)
                && portraits[startCharacter][startExpression].Contains(startFrame)
                ? (startCharacter, startExpression, startFrame)
                : GetFirstPortrait();

        SetValues(characterSlider, portraits.Keys, selectedCharacter);
        RefreshExpressions(selectedExpression);
        RefreshFrames(selectedFrame);

        characterSlider.OnValueChange = _ =>
        {
            RefreshExpressions(expressionSlider.Values[expressionSlider.Index].Item2);
            RefreshFrames(frameSlider.Values[frameSlider.Index].Item2);
            SaveSelection();
        };
        expressionSlider.OnValueChange = _ =>
        {
            RefreshFrames(frameSlider.Values[frameSlider.Index].Item2);
            SaveSelection();
        };
        frameSlider.OnValueChange = _ => SaveSelection();
    }

    public TextMenu.Option<string> CharacterSlider(string label)
    {
        characterSlider.Label = label;
        return characterSlider;
    }

    public TextMenu.Option<string> ExpressionSlider(string label)
    {
        expressionSlider.Label = label;
        return expressionSlider;
    }

    public TextMenu.Option<string> FrameSlider(string label)
    {
        frameSlider.Label = label;
        return frameSlider;
    }

    public TextMenu.Item Preview() => new AvatarPortraitPreview(GetSelectedPath);

    private void RefreshExpressions(string preferredExpression)
    {
        SetValues(expressionSlider, portraits[characterSlider.Values[characterSlider.Index].Item2].Keys, preferredExpression);
    }

    private void RefreshFrames(string preferredFrame)
    {
        string character = characterSlider.Values[characterSlider.Index].Item2;
        string expression = expressionSlider.Values[expressionSlider.Index].Item2;
        SetValues(frameSlider, portraits[character][expression], preferredFrame);
    }

    private string GetSelectedPath()
    {
        string character = characterSlider.Values[characterSlider.Index].Item2;
        string expression = expressionSlider.Values[expressionSlider.Index].Item2;
        string frame = frameSlider.Values[frameSlider.Index].Item2;
        return $"{character}/{expression}{frame}";
    }

    private void SaveSelection() => saveSelection(GetSelectedPath());

    private static void SetValues(TextMenu.Option<string> slider, IEnumerable<string> options, string preferredValue)
    {
        slider.Values.Clear();
        string[] values = options.ToArray();
        int selectedIndex = Array.FindIndex(
            values, option => StringComparer.OrdinalIgnoreCase.Equals(option, preferredValue)
        );
        if (selectedIndex < 0)
            selectedIndex = 0;

        for (int i = 0; i < values.Length; i++)
        {
            string option = values[i];
            slider.Add(option, option, i == selectedIndex);
        }
    }

    private (string Character, string Expression, string Frame) GetFirstPortrait()
    {
        var character = portraits.First();
        var expression = character.Value.First();
        return (character.Key, expression.Key, expression.Value.First());
    }

    private static bool TrySplitPortraitPath(
        string path,
        out string character,
        out string expression,
        out string frame
    )
    {
        int separator = path.IndexOf("/", StringComparison.Ordinal);
        int animationStart = separator + 1;
        int frameStart = path.Length;
        while (frameStart > animationStart && char.IsAsciiDigit(path[frameStart - 1]))
            frameStart--;

        if (separator <= 0 || separator == path.Length - 1
            || path.IndexOf("/", animationStart, StringComparison.Ordinal) >= 0
            || frameStart == animationStart || frameStart == path.Length)
        {
            character = expression = frame = string.Empty;
            return false;
        }

        character = path[..separator];
        expression = path[animationStart..frameStart];
        frame = path[frameStart..];
        return true;
    }
}

internal sealed class AvatarPortraitPreview : TextMenu.Item
{
    private const float PreviewSize = 96f;
    private readonly Func<string> getSelectedPath;

    public AvatarPortraitPreview(Func<string> getSelectedPath)
    {
        this.getSelectedPath = getSelectedPath;
        Selectable = false;
    }

    public override float Height() => PreviewSize + 16f;

    public override void Render(Vector2 position, bool highlighted)
    {
        MTexture portrait = GFX.Portraits[getSelectedPath()];
        float scale = PreviewSize / Math.Max(portrait.Width, portrait.Height);
        portrait.DrawCentered(position + Vector2.UnitX * (Container.Width / 2f), Color.White * Container.Alpha, scale);
    }
}
#endif
