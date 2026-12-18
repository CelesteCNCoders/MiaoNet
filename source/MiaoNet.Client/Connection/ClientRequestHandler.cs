using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

internal sealed class ClientRequestHandler
{
    private readonly MiaoNetContext context;

    public ClientRequestHandler(MiaoNetContext context)
    {
        this.context = context;
    }
    public void HandlePacket(ClientState state, PacketEnvelope envelope, PacketBeTeleportedRequest request)
    {
        if (Engine.Scene is not Level level)
        {
            context.Response(envelope, new PacketBeTeleportedResponse(null));
            return;
        }

        Player? player = level.Tracker.GetEntity<Player>();
        Vector2 position;
        if (player is not null)
        {
            position = player.Position;
        }
        else
        {
            PlayerDeadBody? body = level.Entities.FindFirst<PlayerDeadBody>();
            if (body is null)
            {
                context.Response(envelope, new PacketBeTeleportedResponse(null));
                return;
            }

            position = body.Position;
        }

        context.Response(envelope, new PacketBeTeleportedResponse(
            PlayerSessionData.CreateFrom(level.Session, position)
        ));
    }

    public void HandlePacket(ClientState state, PacketEnvelope envelope, PacketModInfoRequest request)
    {
        if (Engine.Scene is not Level level)
        {
            context.Response(envelope, new PacketModInfoResponse(PacketModInfoResponse.Result.MapChanged));
            return;
        }

        PlayerMapLocation currentMap = new(level.Session.Area.SID, level.Session.Area.Mode);
        if (currentMap != request.Map)
        {
            context.Response(envelope, new PacketModInfoResponse(PacketModInfoResponse.Result.MapChanged));
            return;
        }

        if (!Everest.Content.TryGet<AssetTypeMap>($"Maps/{request.Map.Sid}", out ModAsset asset)
            || asset.Source?.Mod is not EverestModuleMetadata mod)
        {
            context.Response(envelope, new PacketModInfoResponse(PacketModInfoResponse.Result.NoModInfo));
            return;
        }

        Language? language = request.Language switch
        {
            LanguageCode.SChinese => Dialog.Languages.GetValueOrDefault("schinese"),
            _ => Dialog.Languages.GetValueOrDefault("english")
        };
        string modName = string.IsNullOrEmpty(mod.Name) || language is null
            ? string.Empty
            : ResolveModName(mod.Name, language);
        context.Response(envelope, new PacketModInfoResponse(
            PacketModInfoResponse.Result.Success,
            mod.Name,
            modName,
            mod.Version
        ));

        static string ResolveModName(string modID, Language language)
        {
            string dialogKey = $"modname_{modID.DialogKeyify()}";
            return language.Cleaned.TryGetValue(dialogKey, out string? name)
                ? name
                : string.Empty;
        }
    }
}
