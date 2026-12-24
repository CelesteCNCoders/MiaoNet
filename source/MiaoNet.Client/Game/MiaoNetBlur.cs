using System.Reflection;
using Microsoft.Xna.Framework.Graphics;
using MonoMod.RuntimeDetour;

namespace Celeste.Mod.MiaoNet;

internal static class MiaoNetBlur
{
    private const int BlurDivisor = 8;
    private const int BlurIterations = 5;
    private const float BlurRadius = 1.6f;

    private delegate void SetRenderTargetsOrig(GraphicsDevice self, RenderTargetBinding[] renderTargets);

    private static Hook? setRenderTargetsHook;
    private static GraphicsDevice? targetDevice;
    private static RenderTarget2D? sceneTarget;
    private static RenderTarget2D? blurTargetA;
    private static RenderTarget2D? blurTargetB;
    private static RenderTargetBinding[]? sceneTargetBindings;
    private static bool capturing;
    private static RenderTarget2D? activeBlurTarget;

    public static void Load()
    {
        MethodInfo? setRenderTargets = typeof(GraphicsDevice).GetMethod(
            nameof(GraphicsDevice.SetRenderTargets),
            BindingFlags.Public | BindingFlags.Instance,
            null,
            [typeof(RenderTargetBinding[])],
            null
        );
        if (setRenderTargets is null)
        {
            Logger.Error(LT.MiaoNet, "Failed to find GraphicsDevice.SetRenderTargets.");
            return;
        }

        MethodInfo detour = typeof(MiaoNetBlur).GetMethod(
            nameof(SetRenderTargetsDetour), BindingFlags.NonPublic | BindingFlags.Static
        )!;
        setRenderTargetsHook = new Hook(setRenderTargets, detour);
    }

    public static void Unload()
    {
        setRenderTargetsHook?.Dispose();
        setRenderTargetsHook = null;
        capturing = false;
        activeBlurTarget = null;
        DisposeTargets();
    }

    public static void BeginFrame(MiaoNetContext? context)
    {
        activeBlurTarget = null;
        capturing = false;

        if (context is null ||
            !context.NeedsBackdropBlur
        )
        {
            return;
        }

        if (!EnsureTargets())
            return;

        capturing = true;
    }

    public static bool EndFrame(MiaoNetContext? context)
    {
        if (!capturing)
        {
            activeBlurTarget = null;
            return false;
        }

        capturing = false;
        activeBlurTarget = null;

        if (targetDevice is null || sceneTarget is null || blurTargetA is null || blurTargetB is null)
            return false;

        var gd = targetDevice;
        try
        {
            // draw the dark backdrop into the captured scene before blurring so that the blurred
            // backgrounds stay as dark as the rest of the dimmed screen
            gd.SetRenderTarget(sceneTarget);
            gd.Viewport = Engine.Viewport;
            if (context is not null && context.ChatComponent.BackdropFade > 0f)
            {
                MiaoNetContext.BeginRender();
                try
                {
                    context.ChatComponent.RenderBackdrop();
                }
                finally
                {
                    MiaoNetContext.EndRender();
                }
            }

            RenderTarget2D source = sceneTarget;
            for (int i = 0; i < BlurIterations; i++)
            {
                DrawBlurPass(source, blurTargetA, Vector2.UnitX);
                DrawBlurPass(blurTargetA, blurTargetB, Vector2.UnitY);
                source = blurTargetB;
            }

            gd.SetRenderTarget(null);
            Draw.SpriteBatch.Begin(
                SpriteSortMode.Deferred,
                BlendState.Opaque,
                SamplerState.LinearClamp,
                DepthStencilState.None,
                RasterizerState.CullNone,
                null,
                Matrix.Identity
            );
            Draw.SpriteBatch.Draw(sceneTarget, Vector2.Zero, Color.White);
            Draw.SpriteBatch.End();

            gd.Viewport = Engine.Viewport;
            activeBlurTarget = blurTargetB;
            return true;
        }
        catch (Exception e)
        {
            Logger.Error(LT.MiaoNet, "Exception occurred while rendering backdrop blur.");
            Logger.LogDetailed(e, LT.MiaoNet);
            try
            {
                Draw.SpriteBatch.End();
            }
            catch
            {
                // ignore, the batch state is unknown after a failure
            }
            try
            {
                gd.SetRenderTarget(null);
                gd.Viewport = Engine.Viewport;
            }
            catch
            {
                // ignore
            }
            return false;
        }
    }

    public static void DrawBackgroundRect(float x, float y, float width, float height, Color color)
    {
        if (width <= 0f || height <= 0f || color.A == 0)
            return;

        if (activeBlurTarget is not null && sceneTarget is not null)
            DrawBlurredRegion(activeBlurTarget, sceneTarget, x, y, width, height, color);
        Draw.Rect(x, y, width, height, color);
    }

    private static void DrawBlurPass(RenderTarget2D source, RenderTarget2D target, Vector2 direction)
    {
        var gd = targetDevice!;
        var effect = MiaoNetGraphics.BackdropBlurEffect;

        gd.SetRenderTarget(target);
        effect.Parameters["TexelSize"].SetValue(new Vector2(1f / target.Width, 1f / target.Height));
        effect.Parameters["Direction"].SetValue(direction);
        effect.Parameters["Radius"].SetValue(BlurRadius);
        Draw.SpriteBatch.Begin(
            SpriteSortMode.Deferred,
            BlendState.Opaque,
            SamplerState.LinearClamp,
            DepthStencilState.None,
            RasterizerState.CullNone,
            effect,
            Matrix.Identity
        );
        Draw.SpriteBatch.Draw(source, new Rectangle(0, 0, target.Width, target.Height), null, Color.White);
        Draw.SpriteBatch.End();
    }

    private static void DrawBlurredRegion(
        RenderTarget2D blurTarget, RenderTarget2D scene,
        float x, float y, float width, float height, Color color
    )
    {
        var viewport = Engine.Viewport;
        float screenScale = Engine.ViewWidth / (float)Engine.Width;
        float blurScaleX = blurTarget.Width / (float)scene.Width;
        float blurScaleY = blurTarget.Height / (float)scene.Height;

        float left = (viewport.X + x * screenScale) * blurScaleX;
        float top = (viewport.Y + y * screenScale) * blurScaleY;
        float right = (viewport.X + (x + width) * screenScale) * blurScaleX;
        float bottom = (viewport.Y + (y + height) * screenScale) * blurScaleY;

        float clippedLeft = Math.Max(left, 0f);
        float clippedTop = Math.Max(top, 0f);
        float clippedRight = Math.Min(right, blurTarget.Width);
        float clippedBottom = Math.Min(bottom, blurTarget.Height);
        if (clippedRight <= clippedLeft || clippedBottom <= clippedTop)
            return;

        int ix = (int)MathF.Floor(clippedLeft);
        int iy = (int)MathF.Floor(clippedTop);
        int iw = Math.Min(blurTarget.Width, (int)MathF.Ceiling(clippedRight)) - ix;
        int ih = Math.Min(blurTarget.Height, (int)MathF.Ceiling(clippedBottom)) - iy;
        if (iw <= 0 || ih <= 0)
            return;

        float alpha = Math.Min(1f, color.A / 255f * 2f);
        if (alpha <= 0f)
            return;

        Draw.SpriteBatch.Draw(
            blurTarget,
            new Vector2(
                (clippedLeft / blurScaleX - viewport.X) / screenScale,
                (clippedTop / blurScaleY - viewport.Y) / screenScale
            ),
            new Rectangle(
                ix, iy,
                Math.Min(blurTarget.Width, (int)MathF.Ceiling(clippedRight)) - ix,
                Math.Min(blurTarget.Height, (int)MathF.Ceiling(clippedBottom)) - iy
            ),
            Color.White * alpha,
            0f,
            Vector2.Zero,
            new Vector2(
                (clippedRight - clippedLeft) / (blurScaleX * screenScale * iw),
                (clippedBottom - clippedTop) / (blurScaleY * screenScale * ih)
            ),
            SpriteEffects.None,
            0f
        );
    }

    private static bool EnsureTargets()
    {
        var gd = Engine.Instance.GraphicsDevice;
        var pp = gd.PresentationParameters;
        int width = pp.BackBufferWidth;
        int height = pp.BackBufferHeight;
        if (width <= 0 || height <= 0)
            return false;

        bool needsRecreate =
            targetDevice != gd ||
            sceneTarget is null || sceneTarget.IsDisposed ||
            blurTargetA is null || blurTargetA.IsDisposed ||
            blurTargetB is null || blurTargetB.IsDisposed ||
            sceneTarget.Width != width || sceneTarget.Height != height;
        if (!needsRecreate)
            return true;

        DisposeTargets();

        int blurWidth = Math.Max(1, width / BlurDivisor);
        int blurHeight = Math.Max(1, height / BlurDivisor);
        targetDevice = gd;
        sceneTarget = new RenderTarget2D(
            gd, width, height, false,
            pp.BackBufferFormat, pp.DepthStencilFormat, 0,
            RenderTargetUsage.PreserveContents
        );
        blurTargetA = new RenderTarget2D(
            gd, blurWidth, blurHeight, false,
            SurfaceFormat.Color, DepthFormat.None, 0,
            RenderTargetUsage.DiscardContents
        );
        blurTargetB = new RenderTarget2D(
            gd, blurWidth, blurHeight, false,
            SurfaceFormat.Color, DepthFormat.None, 0,
            RenderTargetUsage.DiscardContents
        );
        sceneTargetBindings = [new RenderTargetBinding(sceneTarget)];
        return true;
    }

    private static void DisposeTargets()
    {
        sceneTargetBindings = null;
        sceneTarget?.Dispose();
        blurTargetA?.Dispose();
        blurTargetB?.Dispose();
        sceneTarget = null;
        blurTargetA = null;
        blurTargetB = null;
        targetDevice = null;
    }

    private static void SetRenderTargetsDetour(
        SetRenderTargetsOrig orig, GraphicsDevice self, RenderTargetBinding[] renderTargets
    )
    {
        if (capturing &&
            sceneTargetBindings is not null &&
            (renderTargets is null || renderTargets.Length == 0))
        {
            orig(self, sceneTargetBindings);
            return;
        }

        orig(self, renderTargets);
    }
}
