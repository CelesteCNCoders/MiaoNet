namespace MiaoNet.NetModSample.DashShooter;

public sealed class DashShooterModule : EverestModule
{
    private DashShooterNetwork? network;

    public static DashShooterModule Instance { get; private set; } = null!;
    public override Type SettingsType => typeof(DashShooterSettings);
    public static DashShooterSettings Settings => (DashShooterSettings)Instance._Settings;

    public override void Load()
    {
        Instance = this;
        network = new();
    }

    public override void Unload()
    {
        network?.Dispose();
        network = null;
    }
}
