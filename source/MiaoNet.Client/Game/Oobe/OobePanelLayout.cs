using Celeste.Mod.UI;

namespace Celeste.Mod.MiaoNet;

internal static class OobePanelLayout
{
    private const float PanelLeft = 60f;
    private const float PanelTop = 120f;
    private const float PanelWidth = 960f;
    private const float PanelHeight = 860f;
    private const float PanelBlockSpacing = 28f;
    private const float PanelImageSpacing = 16f;
    private const float MaxImageUpscale = 1.25f;

    internal abstract class Block
    {
    }

    internal sealed class TextBlock : Block
    {
        internal TextBlock(string key, params OobeParagraphLayout.InlineInput[] inputs)
        {
            Key = key;
            Inputs = inputs;
        }

        internal string Key { get; }
        internal OobeParagraphLayout.InlineInput[] Inputs { get; }
    }

    internal sealed class ImageRow : Block
    {
        internal ImageRow(params string[] paths) => Paths = paths;

        internal string[] Paths { get; }
    }

    internal readonly struct Line
    {
        internal Line(List<OobeParagraphLayout.Atom> atoms, Vector2 position)
        {
            Atoms = atoms;
            Position = position;
        }

        internal List<OobeParagraphLayout.Atom> Atoms { get; }
        internal Vector2 Position { get; }
    }

    internal readonly struct Picture
    {
        internal Picture(MTexture texture, Vector2 position, float scale)
        {
            Texture = texture;
            Position = position;
            Scale = scale;
        }

        internal MTexture Texture { get; }
        internal Vector2 Position { get; }
        internal float Scale { get; }
    }

    private sealed class Part
    {
        internal List<List<OobeParagraphLayout.Atom>>? Lines { get; set; }
        internal List<MTexture>? Textures { get; set; }
        internal List<Picture>? Pictures { get; set; }
        internal float Height { get; set; }
    }

    internal sealed class Panel
    {
        internal readonly List<Line> Lines = [];
        internal readonly List<Picture> Pictures = [];

        internal void Draw(float alpha, float offsetX)
        {
            foreach (Picture picture in Pictures)
            {
                picture.Texture.DrawJustified(
                    picture.Position + new Vector2(offsetX, 0f),
                    new Vector2(0.5f, 0.5f), Color.White * alpha, picture.Scale
                );
            }

            foreach (Line line in Lines)
                OobeParagraphLayout.DrawAtoms(line.Atoms, line.Position + new Vector2(offsetX, 0f), alpha);
        }
    }

    internal static Panel? Build(OobeStep step, IReadOnlyDictionary<string, MTexture> images)
    {
        List<OobePanelLayout.Block>? blocks = OobePanelCatalog.GetBlocks(step, MiaoNetModule.Settings);
        if (blocks is null)
            return null;

        var parts = new List<Part>();
        float textHeight = 0f;
        int imageParts = 0;

        foreach (Block block in blocks)
        {
            switch (block)
            {
                case TextBlock text:
                {
                    List<List<OobeParagraphLayout.Atom>> lines = OobeParagraphLayout.BuildLines(
                        Dialog.Clean(text.Key), text.Inputs
                    );
                    if (lines.Count == 0)
                        break;

                    parts.Add(new Part { Lines = lines });
                    textHeight += OobeParagraphLayout.LinesHeight(lines);
                    break;
                }

                case ImageRow row:
                {
                    List<MTexture> textures = [.. row.Paths.Select(path => images.GetValueOrDefault(path)).OfType<MTexture>()];
                    if (textures.Count == 0)
                        break;

                    parts.Add(new Part { Textures = textures });
                    imageParts++;
                    break;
                }
            }
        }

        if (parts.Count == 0)
            return null;

        float spacing = PanelBlockSpacing * (parts.Count - 1);
        float imageBudget = imageParts > 0
            ? Math.Max(0f, PanelHeight - textHeight - spacing) / imageParts
            : 0f;

        float totalHeight = textHeight + spacing;
        foreach (Part part in parts)
        {
            if (part.Textures is null)
                continue;

            part.Pictures = LayoutImages(part.Textures, imageBudget, out float partHeight);
            part.Height = partHeight;
            totalHeight += part.Height;
        }

        var panel = new Panel();
        float y = PanelTop + Math.Max(0f, (PanelHeight - totalHeight) * 0.5f);

        foreach (Part part in parts)
        {
            if (part.Lines is not null)
            {
                List<List<OobeParagraphLayout.Atom>> lines = part.Lines;
                float width = 0f;
                foreach (List<OobeParagraphLayout.Atom> line in lines)
                    width = Math.Max(width, OobeParagraphLayout.AtomsWidth(line));

                float x = PanelLeft + (PanelWidth - width) * 0.5f;
                foreach (List<OobeParagraphLayout.Atom> line in lines)
                {
                    float lineHeight = OobeParagraphLayout.AtomsHeight(line);
                    panel.Lines.Add(new Line(line, new Vector2(x, y + lineHeight * 0.5f)));
                    y += lineHeight;
                }
            }
            else if (part.Pictures is not null)
            {
                foreach (Picture picture in part.Pictures)
                {
                    panel.Pictures.Add(new Picture(
                        picture.Texture, picture.Position + new Vector2(PanelLeft, y), picture.Scale
                    ));
                }

                y += part.Height;
            }

            y += PanelBlockSpacing;
        }

        return panel;
    }

    /// <summary>
    /// Places the screenshots of one block in a single row. Positions are relative to the top left
    /// of the block.
    /// </summary>
    private static List<Picture> LayoutImages(IReadOnlyList<MTexture> textures, float maxHeight, out float height)
    {
        if (maxHeight <= 0f)
        {
            height = 0f;
            return [];
        }

        int count = textures.Count;
        float cellWidth = (PanelWidth - PanelImageSpacing * (count - 1)) / count;
        var pictures = new List<Picture>(count);
        var scales = new float[count];
        height = 0f;

        for (int i = 0; i < count; i++)
        {
            MTexture texture = textures[i];
            float scale = Math.Min(MaxImageUpscale, Math.Min(cellWidth / texture.Width, maxHeight / texture.Height));
            scales[i] = scale;
            height = Math.Max(height, texture.Height * scale);
        }

        for (int i = 0; i < count; i++)
        {
            pictures.Add(new Picture(
                textures[i],
                new Vector2(i * (cellWidth + PanelImageSpacing) + cellWidth * 0.5f, height * 0.5f),
                scales[i]
            ));
        }

        return pictures;
    }

}
