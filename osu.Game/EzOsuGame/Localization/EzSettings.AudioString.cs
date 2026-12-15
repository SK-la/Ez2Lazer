// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.EzOsuGame.Localization
{
    public class EzSettingsAudioString
    {
        #region 音频设备设置

        public static readonly EzLocalizationManager.EzLocalisableString AUDIO_DEVICE_OUTPUT_HINT = new EzLocalizationManager.EzLocalisableString(
            "| 选择 | 输出路径 |"
            + "\n| --- | --- |"
            + "\n| 默认设备 + 勾选 Legacy | NAudio WASAPI 共享 |"
            + "\n| 取消 Legacy（实验性） | BassWasapi 共享 |"
            + "\n| 设备 (WASAPI Exclusive) | BassWasapi 独占 |"
            + "\n| 设备 (ASIO) | ASIO |"
            + "\n\n细节与注意事项见 wiki「游戏设置」。",
            "| Selection | Output path |"
            + "\n| --- | --- |"
            + "\n| Default + Legacy on | NAudio WASAPI shared |"
            + "\n| Legacy off (experimental) | BassWasapi shared |"
            + "\n| Device (WASAPI Exclusive) | BassWasapi exclusive |"
            + "\n| Device (ASIO) | ASIO |"
            + "\n\nDetails: wiki Game Settings.");

        public static readonly EzLocalizationManager.EzLocalisableString LEGACY_AUDIO_HINT = new EzLocalizationManager.EzLocalisableString(
            "| Legacy | 输出路径 |"
            + "\n| --- | --- |"
            + "\n| 勾选 | NAudio WASAPI 共享（Ez 默认） |"
            + "\n| 取消 | BassWasapi 共享（官方实验性） |"
            + "\n\n与下方「(WASAPI Exclusive) / (ASIO)」无关。",
            "| Legacy | Output path |"
            + "\n| --- | --- |"
            + "\n| On | NAudio WASAPI shared (Ez default) |"
            + "\n| Off | BassWasapi shared (official experimental) |"
            + "\n\nIndependent of (WASAPI Exclusive) / (ASIO) below.");

        public static readonly EzLocalizationManager.EzLocalisableString ASIO_SAMPLE_RATE_LABEL = new EzLocalizationManager.EzLocalisableString(
            "ASIO 输出格式（内部 PCM）",
            "ASIO Output Format (Internal PCM)");

        public static readonly EzLocalizationManager.EzLocalisableString ASIO_SAMPLE_RATE_HINT = new EzLocalizationManager.EzLocalisableString(
            "仅在关闭「外部 PCM」时生效。所有音频仍会混音到统一的输出采样率。"
            + "\n推荐 48000 Hz，次选 44100 Hz。",
            "Only applies when External PCM is off. All audio is still mixed to a single output sample rate."
            + "\n48000 Hz is recommended; 44100 Hz is the alternative.");

        public static readonly EzLocalizationManager.EzLocalisableString ASIO_BUFFER_SIZE_LABEL = new EzLocalizationManager.EzLocalisableString(
            "ASIO 缓冲区大小（内部 PCM）",
            "ASIO Buffer Size (Internal PCM)");

        public static readonly EzLocalizationManager.EzLocalisableString ASIO_BUFFER_SIZE_HINT = new EzLocalizationManager.EzLocalisableString(
            "仅在关闭「外部 PCM」时生效。数值越低延迟越低，过低可能爆音或无法启动。",
            "Only applies when External PCM is off. Lower values reduce latency but may crackle or fail to start.");

        public static readonly EzLocalizationManager.EzLocalisableString ASIO_PASSTHROUGH_LABEL = new EzLocalizationManager.EzLocalisableString(
            "ASIO 外部 PCM（推荐）",
            "ASIO External PCM (Recommended)");

        public static readonly EzLocalizationManager.EzLocalisableString ASIO_PASSTHROUGH_HINT = new EzLocalizationManager.EzLocalisableString(
            "开启：输出采样率、位深与缓冲区由 ASIO 驱动控制面板决定，游戏不覆盖（外部 PCM）。"
            + "\n关闭：使用下方游戏内设置指定输出格式（内部 PCM，适用于无驱动面板的设备）。"
            + "\n无论哪种模式，多路音效都会在混音后以统一格式输出。",
            "On: sample rate, bit depth, and buffer follow the ASIO driver control panel; the game does not override (external PCM)."
            + "\nOff: use the in-game settings below (internal PCM; for devices without a driver panel)."
            + "\nIn both modes, multiple sounds are mixed to one output format.");

        public static readonly EzLocalizationManager.EzLocalisableString ASIO_RELOAD_DRIVER_LABEL = new EzLocalizationManager.EzLocalisableString(
            "重新加载 ASIO 驱动",
            "Reload ASIO Driver");

        public static readonly EzLocalizationManager.EzLocalisableString ASIO_RELOAD_DRIVER_HINT = new EzLocalizationManager.EzLocalisableString(
            "释放本程序占用的音频设备后，按当前输出设备选择重新初始化，并重新读取驱动当前生效的格式与缓冲区。",
            "Releases audio resources held by the game, re-initialises the current output device, and re-reads the driver's active format and buffer settings.");

        public static readonly EzLocalizationManager.EzLocalisableString ASIO_RELOAD_DRIVER_FAILED_NOTIFICATION = new EzLocalizationManager.EzLocalisableString(
            "ASIO 驱动重新加载失败。请确认驱动控制面板中的设置，或尝试重启游戏。",
            "ASIO driver reload failed. Check the driver control panel settings, or try restarting the game.");

        public static readonly EzLocalizationManager.EzLocalisableString ASIO_OUTPUT_UNAVAILABLE_NOTIFICATION = new EzLocalizationManager.EzLocalisableString(
            "ASIO 输出未能启动，当前没有声音。请尝试重启游戏；若仍失败，请关闭占用该 ASIO 驱动的其他程序，或切换到其他音频设备。",
            "ASIO output failed to start; there is no audio. Try restarting the game. If it still fails, close other apps using this ASIO driver or switch to another audio device.");

        public static readonly EzLocalizationManager.EzLocalisableString WASAPI_EXCLUSIVE_BUFFER_LABEL = new EzLocalizationManager.EzLocalisableString(
            "WASAPI Exclusive 缓冲",
            "WASAPI Exclusive Buffer");

        public static readonly EzLocalizationManager.EzLocalisableString WASAPI_EXCLUSIVE_BUFFER_HINT = new EzLocalizationManager.EzLocalisableString(
            "Auto 会从较低延迟开始自动阶梯尝试；手动值过低可能导致无法启动并回退到更大缓冲。",
            "Auto tries a low-latency ladder automatically; a manual value that is too low may fail to start and step up to a larger buffer.");

        public static readonly EzLocalizationManager.EzLocalisableString WASAPI_EXCLUSIVE_UNAVAILABLE_NOTIFICATION = new EzLocalizationManager.EzLocalisableString(
            "WASAPI Exclusive 输出未能启动，当前没有声音。请尝试提高 Exclusive 缓冲，或切换到其他音频设备。",
            "WASAPI Exclusive output failed to start; there is no audio. Try a larger Exclusive buffer, or switch to another audio device.");

        public static readonly EzLocalizationManager.EzLocalisableString OUTPUT_SAMPLE_RATE_LABEL = new EzLocalizationManager.EzLocalisableString(
            "输出采样率",
            "Output Sample Rate");

        public static readonly EzLocalizationManager.EzLocalisableString OUTPUT_SAMPLE_RATE_HINT = new EzLocalizationManager.EzLocalisableString(
            "列表来自当前输出设备。默认值跟随系统；只有设备报告支持时才能自定义。",
            "The list comes from the current output device. The default follows the system; custom values are available only when the device reports support.");

        public static readonly EzLocalizationManager.EzLocalisableString OUTPUT_BUFFER_SIZE_LABEL = new EzLocalizationManager.EzLocalisableString(
            "输出缓冲区",
            "Output Buffer");

        public static readonly EzLocalizationManager.EzLocalisableString OUTPUT_BUFFER_SIZE_HINT = new EzLocalizationManager.EzLocalisableString(
            "列表来自当前输出设备的缓冲周期。默认值跟随系统；更小的缓冲区通常延迟更低，但可能增加爆音风险。",
            "The list comes from the current output device's buffer periods. The default follows the system; smaller buffers usually reduce latency but may cause crackling.");

        public static readonly EzLocalizationManager.EzLocalisableString OUTPUT_LOW_LATENCY_LABEL = new EzLocalizationManager.EzLocalisableString(
            "低延迟输出",
            "Low-Latency Output");

        public static readonly EzLocalizationManager.EzLocalisableString OUTPUT_LOW_LATENCY_HINT = new EzLocalizationManager.EzLocalisableString(
            "使用设备支持的低延迟输出路径。默认关闭并跟随系统；建议先选择设备列表中的缓冲区，再开启此项。",
            "Uses the low-latency output path reported by the device. Off by default to follow the system; choose a listed device buffer before enabling it.");

        #endregion
    }
}
