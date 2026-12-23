using MiaoNet.ClientShared;

namespace Celeste.Mod.MiaoNet;

/// <summary>
/// Owns the component set and drives its lifecycle in the original construction, update
/// and render order. The status component runs independently of the connection state;
/// the remaining components only update and render while connected.
/// </summary>
internal sealed class ComponentHost
{
    private readonly List<MiaoNetComponent> components;
    private readonly List<MiaoNetComponent> renderableComponents;

    public ComponentHost(MiaoNetContext context)
    {
        var main = MainComponent = new MainComponent(context);
        var pl = PlayerListComponent = new PlayerListComponent(context);
        var chat = ChatComponent = new ChatComponent(context);
        var dm = new DebugMapComponent(context);
        var em = EmoteComponent = new EmoteComponent(context);
        Companion = new CompanionComponent(context);
        components = [main, pl, chat, dm, em, Companion];
        renderableComponents = [dm, chat, pl];

        StatusComponent = new StatusComponent(context);
    }

    public MainComponent MainComponent { get; }

    public PlayerListComponent PlayerListComponent { get; }

    public EmoteComponent EmoteComponent { get; }

    public ChatComponent ChatComponent { get; }

    public StatusComponent StatusComponent { get; }

    public CompanionComponent Companion { get; }

    public void OnConnected()
        => components.ForEach(c => c.OnConnected());

    public void Update()
        => components.ForEach(c => c.Update());

    public void RenderConnected()
        => renderableComponents.ForEach(c => c.Render());

    public void RenderStatus()
        => StatusComponent.Render();

    public IEnumerable<CleanupStep> DisconnectSteps()
        => components.Select(component =>
            new CleanupStep($"disconnect component {component.GetType().FullName}", component.OnDisconnected));
}
