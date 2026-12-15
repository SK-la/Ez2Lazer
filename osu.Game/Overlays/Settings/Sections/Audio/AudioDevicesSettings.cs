// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Asio;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Game.EzOsuGame.Audio;
using osu.Game.EzOsuGame.Configuration;
using osu.Game.EzOsuGame.Localization;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Localisation;
using osu.Game.Overlays.Notifications;

namespace osu.Game.Overlays.Settings.Sections.Audio
{
    public partial class AudioDevicesSettings : SettingsSubsection
    {
        protected override LocalisableString Header => AudioSettingsStrings.AudioDevicesHeader;

        [Resolved]
        private AudioManager audio { get; set; } = null!;

        [Resolved]
        private Ez2ConfigManager ezConfig { get; set; } = null!;

        [Resolved]
        private INotificationOverlay? notifications { get; set; }

        private AsioFormatDropdown? sampleRateDropdown;
        private SettingsItemV2? sampleRateSettingsItem;

        private FormDropdown<int>? bufferSizeDropdown;
        private SettingsItemV2? bufferSizeSettingsItem;

        private OutputSampleRateDropdown? outputSampleRateDropdown;
        private SettingsItemV2? outputSampleRateSettingsItem;

        private OutputBufferDropdown? outputBufferDropdown;
        private SettingsItemV2? outputBufferSettingsItem;

        private FormCheckBox? outputLowLatency;
        private SettingsItemV2? outputLowLatencySettingsItem;

        private AudioDeviceDropdown dropdown = null!;
        private SettingsItemV2? outputDeviceSettingsItem;

        private FormCheckBox? legacyAudio;
        private FormCheckBox? asioPassThrough;
        private SettingsItemV2? asioPassThroughSettingsItem;

        private SettingsButtonV2? reloadAsioDriverButton;

        private Bindable<int> configSampleRate = null!;
        private Bindable<int> configBitDepth = null!;
        private Bindable<int> configBufferSize = null!;
        private Bindable<bool> configAsioUseExternalPCM = null!;
        private Bindable<int> configExclusiveBufferMs = null!;

        private bool suppressAsioFormatChanges;
        private bool updatingOutputCapabilities;

        [BackgroundDependencyLoader]
        private void load()
        {
            configSampleRate = ezConfig.GetBindable<int>(Ez2Setting.AsioSampleRate);
            configBitDepth = ezConfig.GetBindable<int>(Ez2Setting.AsioBitDepth);
            configBufferSize = ezConfig.GetBindable<int>(Ez2Setting.AsioBufferSize);
            configAsioUseExternalPCM = ezConfig.GetBindable<bool>(Ez2Setting.AsioUseExternalPCM);
            configExclusiveBufferMs = ezConfig.GetBindable<int>(Ez2Setting.WasapiExclusiveBufferMs);

            Children = new Drawable[]
            {
                outputDeviceSettingsItem = new SettingsItemV2(dropdown = new AudioDeviceDropdown
                {
                    Caption = AudioSettingsStrings.OutputDevice,
                    HintText = EzSettingsAudioString.AUDIO_DEVICE_OUTPUT_HINT,
                })
                {
                    Keywords = new[] { "speaker", "headphone", "output" }
                },
                outputSampleRateSettingsItem = new SettingsItemV2(outputSampleRateDropdown = new OutputSampleRateDropdown
                {
                    Caption = EzSettingsAudioString.OUTPUT_SAMPLE_RATE_LABEL,
                    HintText = EzSettingsAudioString.OUTPUT_SAMPLE_RATE_HINT,
                    Current = audio.OutputSampleRate,
                    Items = new[] { 0, audio.OutputSampleRate.Value }.Distinct().ToList(),
                })
                {
                    Keywords = new[] { "output", "sample", "rate", "frequency", "format" },
                },
                outputBufferSettingsItem = new SettingsItemV2(outputBufferDropdown = new OutputBufferDropdown
                {
                    Caption = EzSettingsAudioString.OUTPUT_BUFFER_SIZE_LABEL,
                    HintText = EzSettingsAudioString.OUTPUT_BUFFER_SIZE_HINT,
                    Current = audio.OutputBufferFrames,
                    Items = new[] { 0, audio.OutputBufferFrames.Value }.Distinct().ToList(),
                })
                {
                    Keywords = new[] { "output", "buffer", "latency" },
                },
                outputLowLatencySettingsItem = new SettingsItemV2(outputLowLatency = new FormCheckBox
                {
                    Caption = EzSettingsAudioString.OUTPUT_LOW_LATENCY_LABEL,
                    HintText = EzSettingsAudioString.OUTPUT_LOW_LATENCY_HINT,
                    Current = audio.OutputLowLatency,
                })
                {
                    Keywords = new[] { "output", "low", "latency" },
                },
            };

            audio.OnAsioOutputUnavailable = () => Schedule(() =>
            {
                notifications?.Post(new SimpleNotification
                {
                    Text = EzSettingsAudioString.ASIO_OUTPUT_UNAVAILABLE_NOTIFICATION,
                });
            });

            audio.OnWindowsOutputRuntimeChanged += onWindowsOutputRuntimeChanged;
            audio.OnNewDevice += onDeviceChanged;
            audio.OnLostDevice += onDeviceChanged;
            dropdown.Current = audio.AudioDevice;

            if (RuntimeInfo.OS == RuntimeInfo.Platform.Windows)
            {
                var initialFormat = AudioExtensions.ToFormatOption(configSampleRate.Value, configBitDepth.Value);
                int initialBuffer = configBufferSize.Value > 0 ? configBufferSize.Value : AudioOutputDefaults.DEFAULT_ASIO_BUFFER_SIZE;

                sampleRateDropdown = new AsioFormatDropdown
                {
                    Caption = EzSettingsAudioString.ASIO_SAMPLE_RATE_LABEL,
                    HintText = EzSettingsAudioString.ASIO_SAMPLE_RATE_HINT,
                    Items = new[] { initialFormat },
                    Current = new Bindable<EzAsioFormatOption>(initialFormat),
                };

                bufferSizeDropdown = new FormDropdown<int>
                {
                    Caption = EzSettingsAudioString.ASIO_BUFFER_SIZE_LABEL,
                    HintText = EzSettingsAudioString.ASIO_BUFFER_SIZE_HINT,
                    Current = configBufferSize,
                    Items = new[] { initialBuffer },
                };

                Add(asioPassThroughSettingsItem = new SettingsItemV2(asioPassThrough = new FormCheckBox
                {
                    Caption = EzSettingsAudioString.ASIO_PASSTHROUGH_LABEL,
                    HintText = EzSettingsAudioString.ASIO_PASSTHROUGH_HINT,
                    Current = configAsioUseExternalPCM,
                })
                {
                    Keywords = new[] { "asio", "pcm", "external", "internal", "passthrough", "driver", "panel" },
                });
                Add(sampleRateSettingsItem = new SettingsItemV2(sampleRateDropdown)
                {
                    Keywords = new[] { "sample", "rate", "frequency", "bit", "depth", "format" },
                });
                Add(bufferSizeSettingsItem = new SettingsItemV2(bufferSizeDropdown)
                {
                    Keywords = new[] { "asio", "buffer", "latency" },
                });
                Add(reloadAsioDriverButton = new SettingsButtonV2
                {
                    Text = EzSettingsAudioString.ASIO_RELOAD_DRIVER_LABEL,
                    TooltipText = EzSettingsAudioString.ASIO_RELOAD_DRIVER_HINT,
                    Keywords = new[] { "asio", "reload", "driver", "refresh", "restart" },
                    Action = reloadAsioDriver,
                });
                Add(new SettingsItemV2(legacyAudio = new LegacyAudioCheckbox())
                {
                    Keywords = new[] { "wasapi", "latency", "exclusive", "legacy", "experimental" },
                });

                audio.SetupAsioConfigurationSync((actualSampleRate, actualBitDepth) =>
                {
                    Schedule(() =>
                    {
                        if (sampleRateDropdown?.Current == null)
                            return;

                        suppressAsioFormatChanges = true;

                        try
                        {
                            var format = AudioExtensions.ToFormatOption(actualSampleRate, actualBitDepth);
                            ensureDropdownContainsValue(sampleRateDropdown, format);
                            sampleRateDropdown.Current.Value = format;
                            configSampleRate.Value = actualSampleRate;
                            configBitDepth.Value = actualBitDepth;

                            requestAudioSettingsListRefresh(getCurrentDeviceSelection());
                            updateAudioDeviceStatusNote(getCurrentDeviceSelection());
                        }
                        finally
                        {
                            suppressAsioFormatChanges = false;
                        }
                    });
                }, actualBufferSize =>
                {
                    Schedule(() =>
                    {
                        suppressAsioFormatChanges = true;

                        try
                        {
                            ensureDropdownContainsValue(bufferSizeDropdown, actualBufferSize);
                            bufferSizeDropdown?.Current.Value = actualBufferSize;
                            updateAudioDeviceStatusNote(getCurrentDeviceSelection());
                        }
                        finally
                        {
                            suppressAsioFormatChanges = false;
                        }
                    });
                });

                legacyAudio.Current.ValueChanged += _ => onDeviceChanged(string.Empty);

                dropdown.Current.ValueChanged += e => onDeviceChanged(e.NewValue);
                sampleRateDropdown.Current.BindValueChanged(e =>
                {
                    if (suppressAsioFormatChanges)
                        return;

                    Logger.Log($"User set ASIO format to {e.NewValue}", LoggingTarget.Runtime, LogLevel.Debug);
                    suppressAsioFormatChanges = true;

                    try
                    {
                        audio.SetAsioFormat(e.NewValue.SampleRate, e.NewValue.BitDepth);
                    }
                    finally
                    {
                        suppressAsioFormatChanges = false;
                    }
                });

                bufferSizeDropdown.Current.BindValueChanged(e =>
                {
                    if (suppressAsioFormatChanges)
                        return;

                    Logger.Log($"User set ASIO buffer size to {e.NewValue}", LoggingTarget.Runtime, LogLevel.Debug);
                    audio.SetAsioBufferSize(e.NewValue);
                    updateAudioDeviceStatusNote(getCurrentDeviceSelection());
                });

                asioPassThrough!.Current.BindValueChanged(e =>
                {
                    Logger.Log($"User set ASIO PCM mode to {(e.NewValue ? "external" : "internal")}", LoggingTarget.Runtime, LogLevel.Debug);
                    audio.SetAsioUseExternalPCM(e.NewValue);
                    refreshAsioSettingVisibility(getCurrentDeviceSelection());
                    updateAudioDeviceStatusNote(getCurrentDeviceSelection());
                }, true);

                setAsioSettingsVisible(false);
            }

            outputSampleRateDropdown!.Current.BindValueChanged(_ => applyOutputSettings());
            outputBufferDropdown!.Current.BindValueChanged(_ => applyOutputSettings());
            outputLowLatency!.Current.BindValueChanged(_ => applyOutputSettings());
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            updateItems();
            updateAudioDeviceStatusNote(getCurrentDeviceSelection());

            Scheduler.AddOnce(() =>
            {
                if (RuntimeInfo.OS == RuntimeInfo.Platform.Windows && sampleRateDropdown != null)
                    initialiseAsioSettings();

                requestAudioSettingsListRefresh(getCurrentDeviceSelection());
            });
        }

        private void initialiseAsioSettings()
        {
            suppressAsioFormatChanges = true;

            try
            {
                string deviceSelection = getCurrentDeviceSelection();
                setAsioSettingsVisible(isAsioSelection(deviceSelection));
                updateAudioDeviceStatusNote(deviceSelection);

                audio.SetWasapiExclusiveBufferMs(configExclusiveBufferMs.Value);

                if (!isAsioSelection(deviceSelection))
                    return;

                audio.SetAsioUseExternalPCM(configAsioUseExternalPCM.Value);

                requestAudioSettingsListRefresh(deviceSelection);

                var format = AudioExtensions.ToFormatOption(configSampleRate.Value, configBitDepth.Value);
                ensureDropdownContainsValue(sampleRateDropdown, format);

                if (sampleRateDropdown?.Current != null && !configAsioUseExternalPCM.Value)
                    sampleRateDropdown.Current.Value = pickSupportedFormat(format);

                // Driver-panel mode: do not push saved fallback values onto the ASIO driver on open.
                if (!configAsioUseExternalPCM.Value)
                {
                    audio.SetAsioFormat(configSampleRate.Value, configBitDepth.Value);
                    audio.SetAsioBufferSize(bufferSizeDropdown?.Current.Value ?? configBufferSize.Value);
                }
            }
            finally
            {
                suppressAsioFormatChanges = false;
            }
        }

        private string getCurrentDeviceSelection() => dropdown.Current.Value ?? audio.AudioDevice.Value ?? string.Empty;

        private static bool isAsioSelection(string? selection) => selection?.Contains("ASIO", StringComparison.Ordinal) == true;

        private static bool isExclusiveSelection(string? selection) => selection?.Contains("WASAPI Exclusive", StringComparison.Ordinal) == true;

        private void onDeviceChanged(string? _)
        {
            Scheduler.AddOnce(() =>
            {
                updateItems();

                string deviceSelection = getCurrentDeviceSelection();
                setAsioSettingsVisible(isAsioSelection(deviceSelection));

                requestAudioSettingsListRefresh(deviceSelection);
                updateAudioDeviceStatusNote(deviceSelection);
            });
        }

        private void requestAudioSettingsListRefresh(string deviceSelection)
        {
            audio.RefreshOutputCapabilities(deviceSelection, () =>
            {
                Schedule(() =>
                {
                    if (!string.Equals(deviceSelection, getCurrentDeviceSelection(), StringComparison.Ordinal))
                        return;

                    refreshOutputCapabilityItems(deviceSelection);

                    if (isAsioSelection(deviceSelection))
                    {
                        refreshAsioFormatItems(deviceSelection);
                        refreshAsioBufferItems(deviceSelection);
                    }

                    updateAudioDeviceStatusNote(deviceSelection);
                });
            });
        }

        private void refreshOutputCapabilityItems(string deviceSelection)
        {
            if (outputSampleRateDropdown == null || outputBufferDropdown == null || outputLowLatency == null)
                return;

            AudioOutputCapabilities capabilities;

            try
            {
                capabilities = audio.GetOutputCapabilities(deviceSelection, audio.OutputSampleRate.Value);
            }
            catch (Exception ex)
            {
                Logger.Log($"Failed to query output capabilities for '{deviceSelection}': {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
                return;
            }

            bool isAsio = isAsioSelection(deviceSelection);
            bool isExclusive = isExclusiveSelection(deviceSelection);
            var sampleRates = capabilities.SampleRates
                                          .Where(rate => rate > 0)
                                          .Distinct()
                                          .OrderBy(rate => rate)
                                          .ToList();

            if (sampleRates.Count == 0 && capabilities.ActiveSampleRate > 0)
                sampleRates.Add(capabilities.ActiveSampleRate);

            var buffers = capabilities.Buffers
                                      .Where(option => option.Frames > 0)
                                      .GroupBy(option => option.Frames)
                                      .Select(group => group.First())
                                      .OrderBy(option => option.Frames)
                                      .ToList();

            updatingOutputCapabilities = true;

            try
            {
                outputSampleRateDropdown.SetActiveSampleRate(capabilities.ActiveSampleRate);
                outputSampleRateDropdown.Current.Disabled = false;
                outputSampleRateDropdown.Items = sampleRates.Prepend(0).Append(audio.OutputSampleRate.Value).Distinct().OrderBy(v => v).ToList();
                outputSampleRateDropdown.Current.Disabled = !capabilities.CanSetSampleRate;

                outputBufferDropdown.SetBufferOptions(buffers, capabilities.DefaultBuffer);
                outputBufferDropdown.Current.Disabled = false;
                outputBufferDropdown.Items = buffers.Select(option => option.Frames).Prepend(0).Append(audio.OutputBufferFrames.Value).Distinct().OrderBy(v => v).ToList();
                outputBufferDropdown.Current.Disabled = !capabilities.CanSetBuffer;

                bool showGenericSettings = !isAsio;
                if (showGenericSettings && sampleRates.Count > 0)
                    outputSampleRateSettingsItem?.Show();
                else
                    outputSampleRateSettingsItem?.Hide();

                if (showGenericSettings && buffers.Count > 0)
                    outputBufferSettingsItem?.Show();
                else
                    outputBufferSettingsItem?.Hide();

                bool lowLatencyAvailable = showGenericSettings && !isExclusive && capabilities.LowLatencyAvailable;

                if (lowLatencyAvailable)
                {
                    outputLowLatency.Current.Disabled = false;
                    outputLowLatencySettingsItem?.Show();
                }
                else
                {
                    outputLowLatency.Current.Disabled = true;
                    outputLowLatencySettingsItem?.Hide();
                }
            }
            finally
            {
                updatingOutputCapabilities = false;
            }
        }

        private void applyOutputSettings()
        {
            if (updatingOutputCapabilities || outputSampleRateDropdown == null || outputBufferDropdown == null || outputLowLatency == null)
                return;

            string deviceSelection = getCurrentDeviceSelection();

            if (isAsioSelection(deviceSelection))
                return;

            int sampleRate = outputSampleRateDropdown.Current.Value;
            int bufferFrames = outputBufferDropdown.Current.Value;
            bool lowLatency = outputLowLatency.Current.Value;

            AudioOutputCapabilities capabilities;

            try
            {
                capabilities = audio.GetOutputCapabilities(deviceSelection, sampleRate);
            }
            catch (Exception ex)
            {
                Logger.Log($"Failed to apply output settings for '{deviceSelection}': {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
                requestAudioSettingsListRefresh(deviceSelection);
                return;
            }

            if (sampleRate > 0 && (!capabilities.CanSetSampleRate || !capabilities.TrySelectSampleRate(sampleRate)))
                sampleRate = 0;

            if (bufferFrames > 0 && (!capabilities.CanSetBuffer || !capabilities.TrySelectBuffer(bufferFrames, out _)))
                bufferFrames = 0;

            if (!capabilities.LowLatencyAvailable)
                lowLatency = false;

            Logger.Log(
                $"User set output format to {(sampleRate > 0 ? $"{sampleRate}Hz" : "system default")}, buffer {(bufferFrames > 0 ? $"{bufferFrames} frames" : "system default")}, low latency {lowLatency}.",
                LoggingTarget.Runtime,
                LogLevel.Debug);

            bool applied;

            try
            {
                applied = audio.ApplyOutputSettings(bufferFrames, sampleRate, lowLatency);
            }
            catch (Exception ex)
            {
                Logger.Log($"Failed to apply output settings for '{deviceSelection}': {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
                requestAudioSettingsListRefresh(deviceSelection);
                return;
            }

            if (applied && isExclusiveSelection(deviceSelection))
                configExclusiveBufferMs.Value = AudioOutputDefaults.WASAPI_EXCLUSIVE_AUTO;

            requestAudioSettingsListRefresh(deviceSelection);
        }

        private void setAsioSettingsVisible(bool visible)
        {
            if (visible)
            {
                asioPassThroughSettingsItem?.Show();
                reloadAsioDriverButton?.Show();
                refreshAsioSettingVisibility(getCurrentDeviceSelection());
            }
            else
            {
                sampleRateSettingsItem?.Hide();
                bufferSizeSettingsItem?.Hide();
                asioPassThroughSettingsItem?.Hide();
                reloadAsioDriverButton?.Hide();
            }
        }

        private void reloadAsioDriver()
        {
            if (reloadAsioDriverButton == null)
                return;

            reloadAsioDriverButton.Enabled.Value = false;

            audio.ReloadCurrentAudioDevice(success =>
            {
                Schedule(() =>
                {
                    reloadAsioDriverButton.Enabled.Value = true;

                    string deviceSelection = getCurrentDeviceSelection();
                    requestAudioSettingsListRefresh(deviceSelection);
                    updateAudioDeviceStatusNote(deviceSelection);

                    if (!success)
                    {
                        notifications?.Post(new SimpleNotification
                        {
                            Text = EzSettingsAudioString.ASIO_RELOAD_DRIVER_FAILED_NOTIFICATION,
                        });
                    }
                });
            });
        }

        private void refreshAsioSettingVisibility(string? deviceSelection)
        {
            bool isAsio = isAsioSelection(deviceSelection);
            bool useExternalPCM = configAsioUseExternalPCM.Value;

            if (!isAsio || useExternalPCM)
            {
                sampleRateSettingsItem?.Hide();
                bufferSizeSettingsItem?.Hide();
            }
            else
            {
                sampleRateSettingsItem?.Show();
                bufferSizeSettingsItem?.Show();
            }
        }

        private void refreshAsioFormatItems(string deviceSelection)
        {
            if (sampleRateDropdown == null)
                return;

            if (!EzAsioDeviceManager.TryParseDeviceSelection(deviceSelection, out string asioName))
            {
                sampleRateDropdown.Items = new[] { AudioExtensions.ToFormatOption(configSampleRate.Value, configBitDepth.Value) };
                return;
            }

            IReadOnlyList<EzAsioFormatOption> supported;

            try
            {
                supported = audio.GetAsioSupportedFormats(asioName);
            }
            catch (Exception ex)
            {
                Logger.Log($"Failed to query ASIO formats for '{asioName}': {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
                supported = new[] { AudioExtensions.ToFormatOption(configSampleRate.Value, configBitDepth.Value) };
            }

            if (supported.Count == 0)
                supported = new[] { AudioExtensions.ToFormatOption(configSampleRate.Value, configBitDepth.Value) };

            sampleRateDropdown.Items = supported;

            var desired = AudioExtensions.ToFormatOption(configSampleRate.Value, configBitDepth.Value);
            var picked = pickSupportedFormat(desired);
            ensureDropdownContainsValue(sampleRateDropdown, picked);

            if (!suppressAsioFormatChanges && !configAsioUseExternalPCM.Value)
            {
                sampleRateDropdown.Current.Value = picked;
                configSampleRate.Value = picked.SampleRate;
                configBitDepth.Value = picked.BitDepth;
            }
        }

        private EzAsioFormatOption pickSupportedFormat(EzAsioFormatOption desired)
        {
            if (sampleRateDropdown?.Items == null)
                return desired;

            if (sampleRateDropdown.Items.Any(i => i == desired))
                return desired;

            return sampleRateDropdown.Items.First();
        }

        private void refreshAsioBufferItems(string deviceSelection)
        {
            if (bufferSizeDropdown == null)
                return;

            if (!EzAsioDeviceManager.TryParseDeviceSelection(deviceSelection, out string asioName))
            {
                bufferSizeDropdown.Items = new[] { configBufferSize.Value };
                return;
            }

            IReadOnlyList<int> supported;

            try
            {
                supported = audio.GetAsioSupportedBufferSizes(asioName);
            }
            catch (Exception ex)
            {
                Logger.Log($"Failed to query ASIO buffer sizes for '{asioName}': {ex.Message}", LoggingTarget.Runtime, LogLevel.Debug);
                supported = new[] { configBufferSize.Value };
            }

            if (supported.Count == 0)
                supported = new[] { configBufferSize.Value > 0 ? configBufferSize.Value : AudioOutputDefaults.DEFAULT_ASIO_BUFFER_SIZE };

            bufferSizeDropdown.Items = supported;

            int desired = configBufferSize.Value > 0 ? configBufferSize.Value : supported[0];
            int picked = pickSupportedBufferSize(desired, supported);
            ensureDropdownContainsValue(bufferSizeDropdown, picked);

            if (!suppressAsioFormatChanges && !configAsioUseExternalPCM.Value)
            {
                bufferSizeDropdown.Current.Value = picked;
                configBufferSize.Value = picked;
            }
        }

        private static int pickSupportedBufferSize(int desired, IReadOnlyList<int> supported)
        {
            if (supported.Contains(desired))
                return desired;

            return supported.OrderBy(v => Math.Abs(v - desired)).First();
        }

        private static void ensureDropdownContainsValue(AsioFormatDropdown? dropdown, EzAsioFormatOption value)
        {
            if (dropdown == null)
                return;

            var items = dropdown.Items?.ToList() ?? new List<EzAsioFormatOption>();

            if (items.Any(i => i == value))
                return;

            dropdown.Items = items.Append(value).Distinct().OrderBy(v => v.SampleRate).ThenBy(v => v.BitDepth).ToList();
        }

        private static void ensureDropdownContainsValue(FormDropdown<int>? dropdown, int value)
        {
            if (dropdown == null)
                return;

            if (dropdown.Items.Contains(value))
                return;

            dropdown.Items = dropdown.Items.Append(value).Distinct().OrderBy(v => v).ToList();
        }

        private void updateItems()
        {
            var deviceItems = new List<string> { string.Empty };
            deviceItems.AddRange(audio.AudioDeviceNames);

            string? preferredDeviceName = audio.AudioDevice.Value;

            if (!string.IsNullOrEmpty(preferredDeviceName) && deviceItems.All(kv => kv != preferredDeviceName))
                deviceItems.Add(preferredDeviceName);

            dropdown.Items = deviceItems
                             .Where(i => i.IsNotNull())
                             .Distinct()
                             .ToList();
        }

        private void updateAudioDeviceStatusNote(string? deviceSelection)
        {
            outputDeviceSettingsItem?.Note.Value = new SettingsNote.Data(
                audio.GetOutputDeviceStatusNote(deviceSelection),
                SettingsNote.Type.Informational);
        }

        private void onWindowsOutputRuntimeChanged() =>
            Schedule(() =>
            {
                string deviceSelection = getCurrentDeviceSelection();
                requestAudioSettingsListRefresh(deviceSelection);
                updateAudioDeviceStatusNote(deviceSelection);
            });

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (audio.IsNotNull())
            {
                audio.OnWindowsOutputRuntimeChanged -= onWindowsOutputRuntimeChanged;
                audio.OnNewDevice -= onDeviceChanged;
                audio.OnLostDevice -= onDeviceChanged;
            }
        }

        private partial class AudioDeviceDropdown : FormDropdown<string>
        {
            protected override LocalisableString GenerateItemText(string item) => string.IsNullOrEmpty(item) ? CommonStrings.Default : base.GenerateItemText(item);
        }

        private partial class AsioFormatDropdown : FormDropdown<EzAsioFormatOption>
        {
            protected override LocalisableString GenerateItemText(EzAsioFormatOption item) => item.DisplayName;
        }

        private partial class OutputSampleRateDropdown : FormDropdown<int>
        {
            private int activeSampleRate;

            public void SetActiveSampleRate(int sampleRate) => activeSampleRate = sampleRate;

            protected override LocalisableString GenerateItemText(int item)
                => item <= 0
                    ? activeSampleRate > 0 ? LocalisableString.Interpolate($"System default ({activeSampleRate} Hz)") : CommonStrings.Default
                    : LocalisableString.Interpolate($"{item} Hz");
        }

        private partial class OutputBufferDropdown : FormDropdown<int>
        {
            private readonly Dictionary<int, double> millisecondsByFrames = new Dictionary<int, double>();
            private AudioBufferOption defaultBuffer;

            public void SetBufferOptions(IReadOnlyList<AudioBufferOption> options, AudioBufferOption defaultBuffer)
            {
                millisecondsByFrames.Clear();

                foreach (var option in options)
                    millisecondsByFrames[option.Frames] = option.Milliseconds;

                this.defaultBuffer = defaultBuffer;
            }

            protected override LocalisableString GenerateItemText(int item)
            {
                if (item <= 0)
                {
                    return defaultBuffer.Frames > 0
                        ? LocalisableString.Interpolate($"System default ({defaultBuffer.Milliseconds:0.##} ms)")
                        : CommonStrings.Default;
                }

                return millisecondsByFrames.TryGetValue(item, out double milliseconds)
                    ? LocalisableString.Interpolate($"{item} frames ({milliseconds:0.##} ms)")
                    : LocalisableString.Interpolate($"{item} frames");
            }
        }
    }

    public partial class LegacyAudioCheckbox : FormCheckBox
    {
        private Bindable<bool> configExperimentalAudio = null!;

        public LegacyAudioCheckbox()
        {
            Caption = AudioSettingsStrings.LegacyAudioLabel;
            HintText = EzSettingsAudioString.LEGACY_AUDIO_HINT;
        }

        [BackgroundDependencyLoader]
        private void load(AudioManager audio)
        {
            configExperimentalAudio = audio.UseExperimentalWasapi.GetBoundCopy();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            Current.ValueChanged += legacy =>
            {
                configExperimentalAudio.Value = !legacy.NewValue;
            };

            configExperimentalAudio.BindValueChanged(experimental =>
            {
                Current.Value = !experimental.NewValue;
            }, true);
        }
    }
}
