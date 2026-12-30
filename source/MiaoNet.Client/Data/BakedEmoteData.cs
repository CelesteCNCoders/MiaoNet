using System.Collections.Immutable;
using System.Globalization;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

public sealed class BakedEmoteData
{
    private readonly int fps;
    private readonly bool loop;
    private readonly ImmutableArray<MTexture> textures;

    public BakedEmoteData(EmoteData emote)
    {
        fps = emote.Fps;
        loop = emote.Loop;
        textures = BakeTextures(emote);
    }

    public MTexture Sample(float time)
    {
        int index = (int)(time * fps);
        index = loop ? index % textures.Length : Math.Min(index, textures.Length - 1);
        return textures[index];
    }

    internal static Atlas GetAtlas(EmoteAtlasCategory category)
        => category switch
        {
            EmoteAtlasCategory.Gameplay => GFX.Game,
            EmoteAtlasCategory.Gui => GFX.Gui,
            EmoteAtlasCategory.Portrait => GFX.Portraits,
            _ => throw new ArgumentException(SR.AtlasCategoryNotFound, nameof(category))
        };

    internal static bool ExpandsToMultipleFrames(Atlas atlas, string key)
        => atlas.HasAtlasSubtexturesAt(key, 1);

    private static ImmutableArray<MTexture> BakeTextures(EmoteData emote)
    {
        var builder = ImmutableArray.CreateBuilder<MTexture>(emote.Frames.Count);
        Atlas atlas = GetAtlas(emote.Category);
        foreach (var frame in emote.Frames)
        {
            string fullFrameName = $"{emote.Prefix}{frame}";
            if (atlas.HasAtlasSubtextures(fullFrameName))
            {
                int i = 0;
                while (atlas.HasAtlasSubtexturesAt(fullFrameName, i))
                {
                    builder.Add(atlas.GetAtlasSubtexturesAt(fullFrameName, i));
                    i++;
                }
            }
            else if (atlas.Has(fullFrameName))
            {
                builder.Add(atlas[fullFrameName]);
            }
            else
            {
                builder.Add(GFX.Game.GetFallback());
                Logger.Warn(LT.MiaoNetEmoteData, string.Format(CultureInfo.InvariantCulture, SR.FrameNotFound, fullFrameName));
                continue;
            }
        }

        if (builder.Count != 0)
            return builder.DrainToImmutable();
        else
            return [atlas.DefaultFallback];
    }
}
