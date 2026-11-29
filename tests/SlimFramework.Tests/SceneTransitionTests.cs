using SlimFramework.SceneTransition;
using Xunit;

namespace SlimFramework.Tests;

public sealed class SceneTransitionTests
{
    [Fact]
    public void TransitionStepper_ProgressesFadeOutSwitchFadeIn_AndBlocksReentry()
    {
        var stepper = new TransitionStepper();
        Assert.Equal(TransitionPhase.Idle, stepper.Phase);
        Assert.False(stepper.IsTransitioning);

        Assert.False(stepper.Start(0.5f, 0.5f));
        Assert.Equal(TransitionPhase.FadingOut, stepper.Phase);
        Assert.Equal(0f, stepper.Alpha, 5);

        // 防重入
        Assert.Throws<InvalidOperationException>(() => stepper.Start(0.2f, 0.2f));

        var midOut = stepper.Step(0.25);
        Assert.True(midOut.AlphaChanged);
        Assert.False(midOut.ReadyToSwitch);
        Assert.Equal(0.5f, stepper.Alpha, 4);

        var doneOut = stepper.Step(0.25);
        Assert.True(doneOut.ReadyToSwitch);
        Assert.Equal(1f, stepper.Alpha, 5);
        Assert.Equal(TransitionPhase.PendingSwitch, stepper.Phase);

        stepper.BeginSwitch();
        Assert.Equal(TransitionPhase.Switching, stepper.Phase);
        // Switching 阶段 Step 不推进遮罩
        Assert.False(stepper.Step(0.5).AlphaChanged);

        Assert.False(stepper.MarkSwitched());
        Assert.Equal(TransitionPhase.FadingIn, stepper.Phase);

        var midIn = stepper.Step(0.25);
        Assert.True(midIn.AlphaChanged);
        Assert.False(midIn.Completed);
        Assert.Equal(0.5f, stepper.Alpha, 4);

        var doneIn = stepper.Step(0.25);
        Assert.True(doneIn.Completed);
        Assert.Equal(0f, stepper.Alpha, 5);
        Assert.Equal(TransitionPhase.Idle, stepper.Phase);
        Assert.False(stepper.IsTransitioning);
    }

    [Fact]
    public void TransitionStepper_HandlesZeroDurations_AndRejectsInvalidValues()
    {
        var stepper = new TransitionStepper();

        Assert.True(stepper.Start(0f, 0f));
        Assert.Equal(TransitionPhase.PendingSwitch, stepper.Phase);
        stepper.BeginSwitch();
        Assert.Equal(TransitionPhase.Switching, stepper.Phase);
        Assert.True(stepper.MarkSwitched());
        Assert.Equal(TransitionPhase.Idle, stepper.Phase);

        Assert.Throws<ArgumentOutOfRangeException>(() => stepper.Start(-0.1f, 0f));
        Assert.Throws<ArgumentOutOfRangeException>(() => stepper.Start(0f, float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SceneTransitionPlugin(-1f));
    }

    [Fact]
    public void SceneTransitionPlugin_RegistersModule()
    {
        var plugin = new SceneTransitionPlugin(0.3f, clearUiOnTransition: false);
        Assert.Equal("scene-transition", plugin.Id);

        using var app = new SlimApp();
        app.Use(plugin);
        var module = app.Get<SceneTransitionModule>();
        Assert.Equal(0.3f, module.DefaultFadeSeconds, 5);
        Assert.False(module.ClearUiOnTransition);
    }
}
