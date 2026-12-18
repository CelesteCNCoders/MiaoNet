namespace MiaoNet.Shared;

public sealed class PacketModShareRequest :
    IPacketRequest<PacketModShareResponse>,
    IContextlessPacket<PacketModShareRequest>
{
    public int TargetPlayerID { get; }
    public PlayerMapLocation Map { get; }
    public LanguageCode Language { get; }

    public PacketModShareRequest(int targetPlayerID, PlayerMapLocation map, LanguageCode language)
    {
        TargetPlayerID = targetPlayerID;
        Map = map;
        Language = language;
    }

    public void Serialize(ref RefBinaryWriter writer)
    {
        writer.Write7BitEncodedInt(TargetPlayerID);
        writer.Write(Map);
        writer.Write((byte)Language);
    }

    public static PacketModShareRequest Deserialize(ref RefBinaryReader reader)
    {
        int targetPlayerID = reader.Read7BitEncodedInt();
        PlayerMapLocation map = reader.Read<PlayerMapLocation>();
        LanguageCode language = reader.ReadByte() == (byte)LanguageCode.SChinese
            ? LanguageCode.SChinese
            : LanguageCode.English;
        return new(targetPlayerID, map, language);
    }
}

public sealed class PacketModShareResponse : IPacketResponse, IContextlessPacket<PacketModShareResponse>
{
    public enum Result : byte
    {
        Success,
        NoSuchPlayer,
        NotInMap,
        MapChanged,
        NoModInfo,
        OtherDoesNotRespond
    }

    public Result Status { get; }
    public string ModID { get; }
    public string ModName { get; }
    public Version ModVersion { get; }

    public PacketModShareResponse(Result status, string modID = "", string modName = "", Version? modVersion = null)
    {
        Status = status;
        ModID = modID;
        ModName = modName;
        ModVersion = modVersion ?? new Version(0, 0, 0);
    }

    public void Serialize(ref RefBinaryWriter writer)
    {
        writer.Write((byte)Status);
        if (Status is Result.Success)
        {
            writer.Write(ModID);
            writer.Write(ModName);
            writer.Write(ModVersion);
        }
    }

    public static PacketModShareResponse Deserialize(ref RefBinaryReader reader)
    {
        Result status = (Result)reader.ReadByte();
        if (!Enum.IsDefined(status))
            throw new InvalidDataException(SR.InvalidModShareResult);
        if (status is not Result.Success)
            return new(status);

        string modID = reader.ReadString();
        string modName = reader.ReadString();
        Version modVersion = reader.ReadVersion();
        if (string.IsNullOrWhiteSpace(modID))
            throw new InvalidDataException(SR.InvalidModShareRecommendation);
        return new(status, modID, modName, modVersion);
    }
}

public sealed class PacketModInfoRequest :
    IPacketRequest<PacketModInfoResponse>,
    IContextlessPacket<PacketModInfoRequest>
{
    public PlayerMapLocation Map { get; }

    public LanguageCode Language { get; }

    public PacketModInfoRequest(PlayerMapLocation map, LanguageCode language)
    {
        Map = map;
        Language = language;
    }

    public void Serialize(ref RefBinaryWriter writer)
    {
        writer.Write(Map);
        writer.Write((byte)Language);
    }

    public static PacketModInfoRequest Deserialize(ref RefBinaryReader reader)
    {
        PlayerMapLocation map = reader.Read<PlayerMapLocation>();
        LanguageCode language = reader.ReadByte() == (byte)LanguageCode.SChinese
            ? LanguageCode.SChinese
            : LanguageCode.English;
        return new(map, language);
    }
}

public sealed class PacketModInfoResponse : IPacketResponse, IContextlessPacket<PacketModInfoResponse>
{
    public enum Result : byte
    {
        Success,
        MapChanged,
        NoModInfo
    }

    public Result Status { get; }
    public string ModID { get; }
    public string ModName { get; }
    public Version ModVersion { get; }

    public PacketModInfoResponse(Result status, string modID = "", string modName = "", Version? modVersion = null)
    {
        Status = status;
        ModID = modID;
        ModName = modName;
        ModVersion = modVersion ?? new Version(0, 0, 0);
    }

    public void Serialize(ref RefBinaryWriter writer)
    {
        writer.Write((byte)Status);
        if (Status is Result.Success)
        {
            writer.Write(ModID);
            writer.Write(ModName);
            writer.Write(ModVersion);
        }
    }

    public static PacketModInfoResponse Deserialize(ref RefBinaryReader reader)
    {
        Result status = (Result)reader.ReadByte();
        if (!Enum.IsDefined(status))
            throw new InvalidDataException(SR.InvalidModInfoResult);
        if (status is not Result.Success)
            return new(status);

        string modID = reader.ReadString();
        string modName = reader.ReadString();
        Version modVersion = reader.ReadVersion();
        if (string.IsNullOrWhiteSpace(modID))
            throw new InvalidDataException(SR.InvalidModInfoRecommendation);
        return new(status, modID, modName, modVersion);
    }
}
