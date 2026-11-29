using SlimFramework.GodotAdapter;

namespace SlimFramework.DemoGame;

/// <summary>适配冒烟用的最小页面。打开时计数并记录带参打开顺序，证明场景真的进了 UI 栈。</summary>
public partial class SmokePage : UiPage, IUiPage<string>
{
    public static int TimesOpened { get; private set; }

    public static string? LastArg { get; private set; }

    public static string? ArgSeenInOnOpen { get; private set; }

    public void OnOpen(string args) => LastArg = args;

    public override void OnOpen()
    {
        TimesOpened++;
        ArgSeenInOnOpen = LastArg;
    }
}
