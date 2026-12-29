namespace Celeste.Mod.MiaoNet;

public sealed partial class MainComponent
{
    private bool groupPhotoCameraMoving;
    private bool groupPhotoCameraForceUpdate;

    private void UpdateGroupPhotoCamera(Level level, Player player, MiaoNetModuleSettings settings)
    {
        if (!settings.GroupPhotoMode || Watching || HeldByOthers || level.InCutscene
            || (groupPhotoCameraMoving && player.StateMachine.State != Player.StFrozen))
        {
            StopGroupPhotoCameraMovement(level);
            return;
        }

        if (level.Paused || context.HasComponentFocus)
        {
            settings.GroupPhotoCameraToggle.ConsumePress();
            return;
        }

        if (settings.GroupPhotoCameraToggle.Pressed && !groupPhotoCameraMoving
            && player.StateMachine.State == Player.StNormal)
        {
            groupPhotoCameraMoving = true;
            groupPhotoCameraForceUpdate = player.ForceCameraUpdate;
            // StFrozen doesn't clear speed
            player.Speed = Vector2.Zero;
            // also reset the sprite
            player.Sprite.Play("idle");
            player.StateMachine.State = Player.StFrozen;
            player.ForceCameraUpdate = false;
        }
        else if (settings.GroupPhotoCameraToggle.Pressed && groupPhotoCameraMoving)
        {
            StopGroupPhotoCameraMovement(level);
        }

        if (!groupPhotoCameraMoving)
            return;

        Vector2 movement = new(Input.MoveX.Value, Input.MoveY.Value);
        level.Camera.Position += movement * 120f * Engine.RawDeltaTime;
        level.Camera.X = MathHelper.Clamp(level.Camera.X, level.Bounds.Left, level.Bounds.Right - Celeste.GameWidth);
        level.Camera.Y = MathHelper.Clamp(level.Camera.Y, level.Bounds.Top, level.Bounds.Bottom - Celeste.GameHeight);
    }

    private void StopGroupPhotoCameraMovement(Level? level)
    {
        if (!groupPhotoCameraMoving)
            return;

        groupPhotoCameraMoving = false;
        Player? player = level?.Tracker.GetEntity<Player>();
        if (player is not null)
        {
            if (player.StateMachine.State == Player.StFrozen)
                player.StateMachine.State = Player.StNormal;
            player.ForceCameraUpdate = groupPhotoCameraForceUpdate;
        }
    }
}
