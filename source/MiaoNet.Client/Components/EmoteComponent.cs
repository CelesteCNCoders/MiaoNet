using MiaoNet.Shared;
using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.MiaoNet;

public sealed class EmoteComponent : MiaoNetComponent
{
    private static bool IsLiveMode => MiaoNetModule.Settings.LiveMode;

    private EmoteWheel? wheel;

    public EmoteComponent(MiaoNetContext context)
        : base(context)
    {
        context.PacketProcessor.EmoteReceived += Context_EmoteReceived;
        context.PacketProcessor.EmoteTextReceived += Context_EmoteTextReceived;
    }

    public override void Update()
    {
        if (Engine.Scene is not Level level)
            return;
        if (level.Paused)
            return;

        Player player = level.Tracker.GetEntity<Player>();
        if (player is null)
            return;

        var settings = MiaoNetModule.Settings;
        var emotes = settings.Emotes;
        var emoteButtons = settings.EmoteButtons;
        if (emotes.Count == 0 || emoteButtons.Count == 0)
            return;

        var minCount = Math.Min(emoteButtons.Count, emotes.Count);
        for (int i = 0; i < minCount; i++)
        {
            if (emoteButtons[i].Pressed)
            {
                emoteButtons[i].ConsumePress();
                string content = emotes[i];
                if (string.IsNullOrEmpty(content))
                    continue;
                if (EmoteData.TryParse(content, out EmoteData emoteData))
                    SendEmote(player, emoteData);
                else
                    SendEmote(player, content);
            }
        }

        if (settings.EnableEmoteWheel)
        {
            if (MInput.ControllerHasFocus)
            {
                if (wheel is null)
                {
                    wheel = new(player);
                    wheel.OnEmote += (te) =>
                    {
                        if (te.Item1 is not null)
                            SendEmote((EmoteData)te.Item1);
                        else
                            SendEmote(te.Item2!);
                    };
                }
                wheel.Tracking = player;
                if (wheel.Scene != player.Scene)
                {
                    wheel.RemoveSelf();
                    level.Add(wheel);
                }
            }
        }
        else
        {
            wheel?.RemoveSelf();
        }
    }

    public bool SendEmote(EmoteData emote)
    {
        if (Engine.Scene is not Level level)
            return false;
        Player player = level.Tracker.GetEntity<Player>();
        if (player is null)
            return false;
        SendEmote(player, emote);
        return true;
    }

    public bool SendEmote(string emoteText)
    {
        if (Engine.Scene is not Level level)
            return false;
        Player player = level.Tracker.GetEntity<Player>();
        if (player is null)
            return false;
        SendEmote(player, emoteText);
        return true;
    }

    private void SendEmote(Player self, EmoteData emote)
    {
        if (IsLiveMode)
            return;
        context.QueuePacket(new PacketEmote(emote));
        context.Companion.Emote(ClientState.Self, emote);
        AddGhostEmote(self, emote, isOnSelf: true);
    }

    private void SendEmote(Player self, string emoteText)
    {
        if (IsLiveMode)
            return;
        context.QueuePacket(new PacketEmoteText(emoteText));
        context.Companion.EmoteText(ClientState.Self, emoteText);
        AddGhostEmote(self, emoteText, isOnSelf: true);
    }

    private void Context_EmoteReceived(OnlinePlayer player, EmoteData emote)
    {
        if (IsLiveMode)
            return;
        int id = player.ID;
        if (context.MainComponent.TryGetGhostTarget(id, out var entity))
        {
            if (entity.Scene is not null)
                AddGhostEmote(entity, emote, isOnSelf: false);
        }
        else
        {
            Logger.Warn(
                LT.MiaoNetEmoteComponent,
                $"Received emote {emote.Prefix}/{emote.Frames[0]} from {player.Info}, but there is no ghost to attach it to."
            );
        }
    }

    private void Context_EmoteTextReceived(OnlinePlayer player, string text)
    {
        if (IsLiveMode)
            return;
        int id = player.ID;
        if (context.MainComponent.TryGetGhostTarget(id, out var entity))
        {
            if (entity.Scene is not null)
                AddGhostEmote(entity, text, isOnSelf: false);
        }
        else
        {
            Logger.Warn(
                LT.MiaoNetEmoteComponent,
                $"Received emote text \"{text}\" from {player.Info}, but there is no ghost to attach it to."
            );
        }
    }

    private static void AddGhostEmote(Entity target, EmoteData emote, bool isOnSelf)
    {
        GhostEmote ghostEmote = new(target, new BakedEmoteData(emote), isOnSelf);
        target.Scene.Add(ghostEmote);
    }

    private static void AddGhostEmote(Entity target, string text, bool isOnSelf)
    {
        GhostEmote ghostEmote = new(target, text, isOnSelf);
        target.Scene.Add(ghostEmote);
    }
}
