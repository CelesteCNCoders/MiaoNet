namespace MiaoNet.ClientShared;

public readonly struct MessageContext
{
    public ModSession Session { get; }

    public IModPlayer Sender { get; }

    public IModPlayer Self => Session.Self;
    
    public bool IsLocal => Sender.ID == Self.ID;

    internal MessageContext(ModSession session, IModPlayer sender)
    {
        Session = session;
        Sender = sender;
    }
}
