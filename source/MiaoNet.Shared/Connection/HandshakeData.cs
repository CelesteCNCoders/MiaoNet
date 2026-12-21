namespace MiaoNet.Shared;

public sealed class HandshakeData : IRefBinarySerializable<HandshakeData>
{
    public LanguageCode LanguageCode { get; }

    public bool IsAuthorize { get; }

    public byte[] AuthenticationData { get; }

    public IReadOnlyList<ModProtocolInfo> NetMods { get; }

    public HandshakeData(LanguageCode languageCode, bool isAuthorize, byte[] authenticationData, IReadOnlyList<ModProtocolInfo> netMods)
    {
        LanguageCode = languageCode;
        IsAuthorize = isAuthorize;
        AuthenticationData = authenticationData;
        NetMods = netMods;
    }

    public void Serialize(ref RefBinaryWriter writer)
    {
        writer.Write((byte)LanguageCode);
        writer.Write(IsAuthorize);
        writer.Write((ushort)AuthenticationData.Length);
        writer.WriteSpan(AuthenticationData);
        writer.Write(NetMods);
    }

    public static HandshakeData Deserialize(ref RefBinaryReader reader)
    {
        LanguageCode LanguageCode = (LanguageCode)reader.ReadByte();
        bool isAuthorize = reader.ReadBoolean();
        ushort authDataLength = reader.ReadUInt16();
        byte[] authData = reader.ReadSpan(authDataLength).ToArray();
        int count = reader.ReadUInt16();
        if (count > ModProtocolInfo.MaxCount)
            throw new InvalidDataException(SR.InvalidModProtocol);
        ModProtocolInfo[] netMods = new ModProtocolInfo[count];
        for (int i = 0; i < count; i++)
        {
            netMods[i] = reader.Read<ModProtocolInfo>();
            if (netMods.AsSpan(0, i).Contains(netMods[i]))
                throw new InvalidDataException(SR.InvalidModProtocol);
        }
        return new HandshakeData(LanguageCode, isAuthorize, authData, netMods);
    }
}
