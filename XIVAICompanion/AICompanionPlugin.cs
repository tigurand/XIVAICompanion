using Dalamud.Game;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Command;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.Automation;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using XIVAICompanion.Configurations;
using XIVAICompanion.Emoting;
using XIVAICompanion.Managers;
using XIVAICompanion.Models;
using XIVAICompanion.Providers;

namespace XIVAICompanion
{
    public class ChatMessage
    {
        public DateTime Timestamp { get; set; }
        public string Author { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
    }
    public class ApiResult
    {
        public bool WasSuccessful { get; set; }
        public JObject? ResponseJson { get; init; }
        public HttpResponseMessage? HttpResponse { get; init; }
        public Exception? Exception { get; init; }
        public int ResponseTokensUsed { get; init; }
        public int? ThinkingBudgetUsed { get; init; }
    }
    public partial class AICompanionPlugin : IDalamudPlugin
    {
        private enum OutputTarget
        {
            PluginDebug,
            GameChat,
            PluginWindow
        }

        private IAiProvider _currentProvider = null!;

        public string Name
        {
            get
            {
                if (configuration == null)
                {
                    return "AI Companion for FFXIV";
                }
                string aiName = string.IsNullOrWhiteSpace(configuration.AIName) ? "AI" : configuration.AIName;
                return $"{aiName}";
            }
        }

        private const string commandName = "/ai";
        private const int minResponseTokens = 512;
        private const int maxResponseTokens = 8192;
        private const int defaultThinkingBudget = minResponseTokens;

        private static readonly HttpClient httpClient = new HttpClient();

        [PluginService] public static ISigScanner SigScanner { get; private set; } = null!;

        private readonly Configuration configuration = null!;

        private bool _drawConfigWindow;

        // Configuration Buffers
        private AiProviderType _providerBuffer;
        private string _apiKeyBuffer = string.Empty;
        private string _openAiApiKeyBuffer = string.Empty;
        private string _openAiBaseUrlBuffer = string.Empty;
        private string _openAiModelBuffer = string.Empty;
        private int _maxTokensBuffer;

        // Model Profile Buffers
        private int _selectedProfileIndex = -1;
        private string _profileNameBuffer = "New Profile";
        private AiProviderType _profileProviderBuffer = AiProviderType.Gemini;
        private string _profileBaseUrlBuffer = string.Empty;
        private string _profileApiKeyBuffer = string.Empty;
        private string _profileModelIdBuffer = string.Empty;
        private int _profileMaxTokensBuffer = 1024;
        private SearchEngineType _profileSearchEngineBuffer = SearchEngineType.Default;
        private string _profileTavilyApiKeyBuffer = string.Empty;
        private string _profileExaApiKeyBuffer = string.Empty;
        private string _profileParallelApiKeyBuffer = string.Empty;
        private string _profileFirecrawlApiKeyBuffer = string.Empty;
        private bool _profileUseAsFallbackBuffer = true;

        private int _defaultModelProfileIndexBuffer = -1;
        private int _thinkingModelProfileIndexBuffer = -1;
        private int _greetingModelProfileIndexBuffer = -1;

        private string _aiNameBuffer = string.Empty;
        private bool _letSystemPromptHandleAINameBuffer;
        private int _addressingModeBuffer;
        private string _localPlayerName = string.Empty;
        private string _customUserNameBuffer = string.Empty;
        private string _systemPromptBuffer = string.Empty;
        private float _temperatureBuffer = 1.0f;
        private CompanionMode _companionModeBuffer = CompanionMode.None;
        private string _entwineCompanionNameBuffer = string.Empty;
        private string _minionToReplaceBuffer = string.Empty;
        private string _npcGlamourerDesignGuidBuffer = string.Empty;
        private List<string> _glamourerDesigns = new();
        private int _selectedGlamourerDesignIndex = -1;
        private string _glamourerDesignFilter = string.Empty;
        private readonly DirectoryInfo _personaFolder;
        private List<string> _personaFiles = new();
        private int _selectedPersonaIndex = -1;
        private string _personaFileFilter = string.Empty;
        private string _saveAsNameBuffer = string.Empty;
        private bool _showOverwriteConfirmation = false;
        private bool _showInvalidNameConfirmation = false;

        private bool _greetOnLoginBuffer;
        private string _loginGreetingPromptBuffer = string.Empty;
        private bool _freshLoginBuffer;
        private bool _hasGreetedThisSession = false;
        private bool _enableHistoryBuffer;
        private int _conversationHistoryLimitBuffer;
        private readonly object _conversationCacheLock = new();
        private readonly Dictionary<string, List<Content>> _conversationCache = new();
        private readonly List<string> _conversationCacheLru = new();
        private const int MaxConversationCacheSize = 10;
        private DirectoryInfo _conversationHistoryFolder;
        private bool _enableAutoFallbackBuffer;
        private bool _enableSearchEngineFallbackBuffer = true;

        private bool _showPromptBuffer;
        private bool _showThoughtsBuffer;
        private bool _removeLineBreaksBuffer;
        private bool _showAdditionalInfoBuffer;
        private bool _useCustomColorsBuffer;
        private Vector4 _foregroundColorBuffer;
        private bool _enableInGameContextBuffer;

        public bool _enableMimickingBuffer;
        private bool _usePetNicknamesBuffer;
        private bool _disableAutomaticUiHideBuffer;
        private bool _disableCutsceneUiHideBuffer;
        private bool _disableGposeUiHideBuffer;
        private bool _disableUserUiHideBuffer;

        // Chat Window Stuff
        private bool _drawChatWindow;
        private string _chatInputBuffer = string.Empty;
        private readonly List<ChatMessage> _historicalChatLog = new();
        private readonly List<ChatMessage> _currentSessionChatLog = new();
        private readonly DirectoryInfo _chatLogsFolder;

        private bool _saveChatToFileBuffer;
        private int _sessionsToLoadBuffer;
        private int _daysToKeepLogsBuffer;
        private string _chatFilterText = string.Empty;

        private bool _shouldScrollToBottom;
        private readonly List<string> _chatInputHistory = new();
        private int _chatHistoryIndex = -1;
        private bool _refocusChatInput;

        // Chat Mode Toggles
        private bool _searchModeBuffer = false;
        private bool _thinkModeBuffer = false;

        // Temporary variables for single-use mode states
        private bool _tempSearchMode = false;
        private bool _tempThinkMode = false;
        private bool _tempFreshMode = false;
        private bool _tempWhisperMode = false;

        private bool _chatFreshMode = false;
        private bool _chatWhisperMode = false;

        // Auto RP Stuff
        private bool _drawAutoRpWindow;
        private bool _isAutoRpRunning = false;
        private string _autoRpTargetNameBuffer = "";
        private bool _autoRpAutoTargetBuffer = false;
        private float _autoRpInitialDelayBuffer;
        private float _autoRpDelayBuffer = 1.5f;
        private bool _autoRpReplyInChannelBuffer;
        private bool _autoRpReplyInSpecificChannelBuffer;
        private int _autoRpSpecificReplyChannelBuffer;

        private bool _autoRpListenSayBuffer = true;
        private bool _autoRpListenTellBuffer = true;
        private bool _autoRpListenShoutBuffer = false;
        private bool _autoRpListenYellBuffer = false;
        private bool _autoRpListenPartyBuffer = true;
        private bool _autoRpListenCrossPartyBuffer = true;
        private bool _autoRpListenAllianceBuffer = false;
        private bool _autoRpListenFreeCompanyBuffer = false;
        private bool _autoRpListenNoviceNetworkBuffer = false;
        private bool _autoRpListenPvPTeamBuffer = false;
        private readonly bool[] _autoRpListenLsBuffers = new bool[8];
        private readonly bool[] _autoRpListenCwlsBuffers = new bool[8];
        private DateTime _lastRpResponseTimestamp = DateTime.MinValue;
        private int _autoRpProcessingFlag = 0;
        private ulong _lastTargetId;
        private string _currentRpPartnerName = string.Empty;
        private readonly Queue<QueuedChatMessage> _chatMessageQueue = new();
        private DateTime _lastQueuedMessageSentTimestampUtc = DateTime.MinValue;
        private const int DefaultChatChunkCooldownMs = 1500;

        private readonly record struct QueuedChatMessage(string Text, int MinDelayMs);

        private bool _openListenerModeBuffer;
        private bool _openListenerListenSayBuffer;
        private bool _openListenerListenTellBuffer;
        private bool _openListenerListenShoutBuffer;
        private bool _openListenerListenYellBuffer;
        private bool _openListenerListenPartyBuffer;
        private bool _openListenerListenCrossPartyBuffer;
        private bool _openListenerListenAllianceBuffer;
        private bool _openListenerListenFreeCompanyBuffer;
        private bool _openListenerListenNoviceNetworkBuffer;
        private bool _openListenerListenPvPTeamBuffer;
        private readonly bool[] _openListenerListenLsBuffers = new bool[8];
        private readonly bool[] _openListenerListenCwlsBuffers = new bool[8];
        private bool _mixedHistoryModeBuffer;

        // Dev Mode Stuff
        private bool _isDevModeEnabled = false;
        private bool _autoReplyToAllTellsBuffer;

        // Minion Stuff
        public ulong _glamouredMinionObjectId;
        private Guid _lastAppliedDesignGuid = Guid.Empty;
        private bool _isWaitingForGlamourer = false;
        private readonly GlamourerManager _glamourerManager;
        private readonly MinionNamingManager _minionNamingManager;
        private readonly EmoteMimickingManager _emoteMimickingManager;

        private enum EntwinePluginState
        {
            NotInstalled,
            Disabled,
            Enabled
        }

        private const uint EntwineCompanionEntityId = 0xE0000000;
        private const uint FakePlayerHomeWorldRowId = ushort.MaxValue;
        private const string EntwineDownloadUrl = "https://entwine.kyuwu.com/";
        private CancellationTokenSource? _entwineAutoSummonCts;

        public bool IsMinionCompanionMode => configuration?.CompanionMode == CompanionMode.Minion;

        public AICompanionPlugin(IDalamudPluginInterface dalamudPluginInterface)
        {
            Service.Initialize(dalamudPluginInterface);

            ECommonsMain.Init(Service.PluginInterface, this);
            _glamourerManager = new GlamourerManager(Service.PluginInterface);
            _minionNamingManager = new MinionNamingManager(Service.NamePlateGui, Service.ObjectTable, configuration);
            _emoteMimickingManager = new EmoteMimickingManager(this, Service.InteropProvider, Service.ClientState, Service.ObjectTable, Service.DataManager, SigScanner);

            configuration = Service.PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
            configuration.Initialize(Service.PluginInterface);

            UpdateCurrentProvider();

            _personaFolder = new DirectoryInfo(Path.Combine(Service.PluginInterface.GetPluginConfigDirectory(), "Personas"));
            _chatLogsFolder = new DirectoryInfo(Path.Combine(Service.PluginInterface.GetPluginConfigDirectory(), "ChatLogs"));
            _conversationHistoryFolder = new DirectoryInfo(Path.Combine(Service.PluginInterface.GetPluginConfigDirectory(), "ConversationHistory"));

            LoadAutoRpConfigIntoBuffers();
            LoadConfigIntoBuffers();

            if (configuration.CompanionMode == CompanionMode.Minion && !string.IsNullOrEmpty(configuration.MinionToReplace) && !string.IsNullOrEmpty(configuration.AIName))
            {
                _minionNamingManager.UpdateNamingConfiguration(configuration.MinionToReplace, configuration.AIName, _glamouredMinionObjectId);
            }

            if (_freshLoginBuffer)
            {
                InitializeConversation();
            }
            else
            {
                LoadConversationHistoryFromDisk();
            }
            LoadAvailablePersonas();
            LoadHistoricalLogs(configuration.AIName);
            DeleteOldLogs();

            Service.PluginInterface.UiBuilder.Draw += DrawConfiguration;
            Service.PluginInterface.UiBuilder.Draw += DrawChatWindow;
            Service.PluginInterface.UiBuilder.Draw += DrawAutoRpWindow;
            Service.PluginInterface.UiBuilder.OpenMainUi += OpenChatWindow;
            Service.PluginInterface.UiBuilder.OpenConfigUi += OpenConfig;

            Service.CommandManager.AddHandler(commandName, new CommandInfo(OnCommand)
            {
                HelpMessage = "Talk to your AI companion. Use /aihelp for commands.",
                ShowInHelp = true
            });

            Service.CommandManager.AddHandler("/aicfg", new CommandInfo(OnCommand)
            {
                HelpMessage = "Opens the configuration window.",
                ShowInHelp = true
            });

            Service.CommandManager.AddHandler("/aiset", new CommandInfo(OnCommand)
            {
                HelpMessage = "Changes the current AI persona to a saved profile.",
                ShowInHelp = true
            });

            Service.CommandManager.AddHandler("/aichat", new CommandInfo(OnCommand)
            {
                HelpMessage = "Opens the dedicated chat window.",
                ShowInHelp = true
            });

            Service.CommandManager.AddHandler("/aihistory", new CommandInfo(OnCommand)
            {
                HelpMessage = "Enables or disables conversation history.",
                ShowInHelp = true
            });

            Service.CommandManager.AddHandler("/aiclear", new CommandInfo(OnCommand)
            {
                HelpMessage = "Clears the current conversation history.",
                ShowInHelp = true
            });

            Service.CommandManager.AddHandler("/aicontext", new CommandInfo(OnCommand)
            {
                HelpMessage = "Enables or disables in-game context.",
                ShowInHelp = true
            });

            Service.CommandManager.AddHandler("/aisummon", new CommandInfo(OnCommand)
            {
                HelpMessage = "Summon a custom NPC, configure in profile.",
                ShowInHelp = true
            });

            Service.CommandManager.AddHandler("/aisearch", new CommandInfo(OnCommand)
            {
                HelpMessage = "Force the AI to search the web for information: /aisearch <query>\n" +
                    "When web search is always enabled, the AI decides whether a search is needed.",
                ShowInHelp = true
            });

            Service.CommandManager.AddHandler("/aithink", new CommandInfo(OnCommand)
            {
                HelpMessage = "Slower, more thoughtful responses for complex questions.",
                ShowInHelp = true
            });

            Service.CommandManager.AddHandler("/aifresh", new CommandInfo(OnCommand)
            {
                HelpMessage = "Ignores conversation history for a single, clean response.",
                ShowInHelp = true
            });

            Service.CommandManager.AddHandler("/aiwhisper", new CommandInfo(OnCommand)
            {
                HelpMessage = "Speak directly to the AI without forwarding your message to your conversation partner.",
                ShowInHelp = true
            });

            Service.CommandManager.AddHandler("/aidev", new CommandInfo(OnCommand)
            {
                HelpMessage = "Enables or disables developer mode.",
                ShowInHelp = false
            });

            Service.CommandManager.AddHandler("/ainormal", new CommandInfo(OnCommand)
            {
                HelpMessage = "Turns off all modes.",
                ShowInHelp = true
            });

            Service.CommandManager.AddHandler("/aimode", new CommandInfo(OnCommand)
            {
                HelpMessage = "Displays current modes status.",
                ShowInHelp = true
            });

            Service.CommandManager.AddHandler("/aialias", new CommandInfo(OnCommand)
            {
                HelpMessage = "Lists all available aliases.",
                ShowInHelp = true
            });

            Service.CommandManager.AddHandler("/aihelp", new CommandInfo(OnCommand)
            {
                HelpMessage = "Displays help for AI Companion commands.",
                ShowInHelp = true
            });

            Service.ClientState.Login += OnLogin;
            Service.ClientState.Logout += OnLogout;

            Service.Framework.RunOnFrameworkThread(() =>
            {
                if (Service.ClientState.IsLoggedIn && Service.ObjectTable.LocalPlayer != null)
                {
                    OnLogin();
                }
            });

            Service.Framework.Update += OnFrameworkUpdate;

            DisableUiHide();
        }

        private string GetSanitizedAiName(string aiName)
        {
            string baseName = string.IsNullOrWhiteSpace(aiName) ? "AI" : aiName;

            string sanitizedName = baseName.Replace(' ', '_');

            foreach (char c in Path.GetInvalidFileNameChars())
            {
                sanitizedName = sanitizedName.Replace(c.ToString(), string.Empty);
            }
            return sanitizedName;
        }

        private void OnFrameworkUpdate(IFramework framework)
        {
            if (Service.ObjectTable.LocalPlayer == null)
            {
                RevertTrackedMinion();
                _isWaitingForGlamourer = false;
            }
            else if (configuration.CompanionMode == CompanionMode.Minion
                && !string.IsNullOrEmpty(configuration.MinionToReplace)
                && !string.IsNullOrEmpty(configuration.NpcGlamourerDesignGuid)
                && Guid.TryParse(configuration.NpcGlamourerDesignGuid, out var desiredDesignGuid)
                && desiredDesignGuid != Guid.Empty)
            {
                var targetCompanion = GetMyMinion();
                var glamouredCompanion = (_glamouredMinionObjectId != 0) ? Service.ObjectTable.FirstOrDefault(o => o.GameObjectId == _glamouredMinionObjectId) : null;

                if (glamouredCompanion != null && glamouredCompanion != targetCompanion)
                {
                    RevertTrackedMinion();
                    glamouredCompanion = null;
                }

                if (targetCompanion != null)
                {
                    if (targetCompanion.GameObjectId != _glamouredMinionObjectId || desiredDesignGuid != _lastAppliedDesignGuid)
                    {
                        if (_glamourerManager.IsApiAvailable)
                        {
                            Service.Log.Info($"Reconciling state for '{targetCompanion.Name.TextValue}'. Applying glamour.");
                            _glamourerManager.ApplyDesign(desiredDesignGuid, targetCompanion);
                            _glamouredMinionObjectId = targetCompanion.GameObjectId;
                            _lastAppliedDesignGuid = desiredDesignGuid;
                            _isWaitingForGlamourer = false;

                            if (!string.IsNullOrEmpty(configuration.MinionToReplace) && !string.IsNullOrEmpty(configuration.AIName))
                            {
                                _minionNamingManager.UpdateNamingConfiguration(configuration.MinionToReplace, configuration.AIName, _glamouredMinionObjectId);
                            }
                        }
                        else if (!_isWaitingForGlamourer)
                        {
                            Service.Log.Info($"Found '{targetCompanion.Name.TextValue}', but Glamourer is not ready. Waiting.");
                            _isWaitingForGlamourer = true;
                        }
                    }
                }
                else if (glamouredCompanion != null)
                {
                    RevertTrackedMinion();
                }
            }
            else
            {
                RevertTrackedMinion();
                _isWaitingForGlamourer = false;
            }

            if (_isWaitingForGlamourer)
            {
                _glamourerManager.RecheckApiAvailability();
                if (_glamourerManager.IsApiAvailable)
                {
                    Service.Log.Info("Glamourer API is now available. Attempting to apply pending glamour.");
                    if (Guid.TryParse(configuration.NpcGlamourerDesignGuid, out var designGuidToApply))
                    {
                        var companionToGlamour = GetMyMinion();

                        if (companionToGlamour != null)
                        {
                            _glamourerManager.ApplyDesign(designGuidToApply, companionToGlamour);
                            _glamouredMinionObjectId = companionToGlamour.GameObjectId;
                            _lastAppliedDesignGuid = designGuidToApply;

                            if (!string.IsNullOrEmpty(configuration.MinionToReplace) && !string.IsNullOrEmpty(configuration.AIName))
                            {
                                _minionNamingManager.UpdateNamingConfiguration(configuration.MinionToReplace, configuration.AIName, _glamouredMinionObjectId);
                            }
                        }
                    }
                    _isWaitingForGlamourer = false;
                }
            }

            if (_isAutoRpRunning && _autoRpAutoTargetBuffer)
            {
                var currentTargetId = Service.TargetManager.Target?.GameObjectId ?? 0;
                if (currentTargetId != _lastTargetId)
                {
                    _lastTargetId = currentTargetId;
                    HandleTargetChange();
                }
            }

            if (_chatMessageQueue.Count == 0) return;

            var nowUtc = DateTime.UtcNow;

            var next = _chatMessageQueue.Peek();
            int requiredChunkCooldownMs = Math.Max(250, next.MinDelayMs);

            if ((nowUtc - _lastQueuedMessageSentTimestampUtc).TotalMilliseconds >= requiredChunkCooldownMs)
            {
                var message = _chatMessageQueue.Dequeue().Text;

                _lastQueuedMessageSentTimestampUtc = nowUtc;

                try
                {
                    Chat.SendMessage(message);
                }
                catch (Exception ex)
                {
                    Service.Log.Error(ex, "[ChatQueue] Failed to send queued chat message.");
                }
            }
        }

        private int GetAutoRpChunkCooldownMs()
        {
            int initialMs = (int)Math.Round(Math.Clamp(configuration.AutoRpConfig.InitialResponseDelaySeconds, 0.0f, 10.0f) * 1000.0f);
            return Math.Max(DefaultChatChunkCooldownMs, initialMs);
        }

        private bool TryEnterAutoRpProcessing()
            => Interlocked.CompareExchange(ref _autoRpProcessingFlag, 1, 0) == 0;

        private void ExitAutoRpProcessing()
            => Interlocked.Exchange(ref _autoRpProcessingFlag, 0);

        private bool IsAutoRpProcessing()
            => Volatile.Read(ref _autoRpProcessingFlag) == 1;

        private void OnLogin()
        {
            if (Service.ObjectTable.LocalPlayer != null)
            {
                _localPlayerName = Service.ObjectTable.LocalPlayer.Name.ToString();
            }

            _entwineAutoSummonCts?.Cancel();
            _entwineAutoSummonCts = null;

            if (configuration.CompanionMode == CompanionMode.Entwine &&
                !string.IsNullOrWhiteSpace(configuration.EntwineCompanionName) &&
                !configuration.EntwineCompanionManuallyDismissed)
            {
                var cts = new CancellationTokenSource();
                _entwineAutoSummonCts = cts;
                Task.Run(() => AutoSummonEntwineOnLoginAsync(cts.Token));
            }

            LoadHistoricalLogs(configuration.AIName);

            if (configuration.GreetOnLogin && !_hasGreetedThisSession)
            {
                _hasGreetedThisSession = true;
                string greetingPrompt = configuration.LoginGreetingPrompt;
                Service.Log.Info("Sending login greeting. Prompt: {Prompt}", greetingPrompt);
                Task.Run(() => SendPrompt(greetingPrompt, isStateless: true, outputTarget: OutputTarget.PluginDebug, partnerName: GetPlayerDisplayName(), isLogin: true));
            }
        }

        private void OnLogout(int type, int code)
        {
            _entwineAutoSummonCts?.Cancel();
            _entwineAutoSummonCts = null;
            EndSession();
        }

        private void EndSession()
        {
            Service.Log.Info("Ending session logic initiated (Logout/Character Change).");
            SaveCurrentSessionLog();
            _currentSessionChatLog.Clear();

            if (_freshLoginBuffer)
            {
                _historicalChatLog.Clear();
                InitializeConversation();
                Service.Log.Info("Conversation history has been reset for the new session.");
                _hasGreetedThisSession = false;
            }

            _localPlayerName = string.Empty;
        }

        private string GetPlayerDisplayName()
        {
            switch (configuration.AddressingMode)
            {
                case 0:
                    return string.IsNullOrEmpty(_localPlayerName) ? "Adventurer" : _localPlayerName;

                case 1:
                    return string.IsNullOrWhiteSpace(configuration.CustomUserName) ? "Adventurer" : configuration.CustomUserName;

                default:
                    return string.IsNullOrEmpty(_localPlayerName) ? "Adventurer" : _localPlayerName;
            }
        }

        private void LoadAutoRpConfigIntoBuffers()
        {
            var rpConfig = configuration.AutoRpConfig;
            _autoRpTargetNameBuffer = rpConfig.TargetName;
            _autoRpAutoTargetBuffer = rpConfig.AutoTarget;
            _autoRpInitialDelayBuffer = rpConfig.InitialResponseDelaySeconds;
            _autoRpDelayBuffer = rpConfig.ResponseDelay;
            _autoRpReplyInChannelBuffer = rpConfig.ReplyInOriginalChannel;
            _autoRpReplyInSpecificChannelBuffer = rpConfig.ReplyInSpecificChannel;
            _autoRpSpecificReplyChannelBuffer = rpConfig.SpecificReplyChannel;
            if (_autoRpSpecificReplyChannelBuffer == -1)
            {
                _autoRpSpecificReplyChannelBuffer = 0;
            }
            _autoReplyToAllTellsBuffer = rpConfig.AutoReplyToAllTells;

            _autoRpListenSayBuffer = rpConfig.ListenSay;
            _autoRpListenTellBuffer = rpConfig.ListenTell;
            _autoRpListenShoutBuffer = rpConfig.ListenShout;
            _autoRpListenYellBuffer = rpConfig.ListenYell;
            _autoRpListenPartyBuffer = rpConfig.ListenParty;
            _autoRpListenCrossPartyBuffer = rpConfig.ListenCrossParty;
            _autoRpListenAllianceBuffer = rpConfig.ListenAlliance;
            _autoRpListenFreeCompanyBuffer = rpConfig.ListenFreeCompany;
            _autoRpListenNoviceNetworkBuffer = rpConfig.ListenNoviceNetwork;
            _autoRpListenPvPTeamBuffer = rpConfig.ListenPvPTeam;
            for (int i = 0; i < 8; i++)
            {
                _autoRpListenLsBuffers[i] = rpConfig.ListenLs[i];
                _autoRpListenCwlsBuffers[i] = rpConfig.ListenCwls[i];
            }

            _openListenerModeBuffer = rpConfig.IsOpenListenerModeEnabled;
            _openListenerListenSayBuffer = rpConfig.OpenListenerListenSay;
            _openListenerListenTellBuffer = rpConfig.OpenListenerListenTell;
            _openListenerListenShoutBuffer = rpConfig.OpenListenerListenShout;
            _openListenerListenYellBuffer = rpConfig.OpenListenerListenYell;
            _openListenerListenPartyBuffer = rpConfig.OpenListenerListenParty;
            _openListenerListenCrossPartyBuffer = rpConfig.OpenListenerListenCrossParty;
            _openListenerListenAllianceBuffer = rpConfig.OpenListenerListenAlliance;
            _openListenerListenFreeCompanyBuffer = rpConfig.OpenListenerListenFreeCompany;
            _openListenerListenNoviceNetworkBuffer = rpConfig.OpenListenerListenNoviceNetwork;
            _openListenerListenPvPTeamBuffer = rpConfig.OpenListenerListenPvPTeam;
            for (int i = 0; i < 8; i++)
            {
                _openListenerListenLsBuffers[i] = rpConfig.OpenListenerListenLs[i];
                _openListenerListenCwlsBuffers[i] = rpConfig.OpenListenerListenCwls[i];
            }
            _mixedHistoryModeBuffer = rpConfig.MixedHistoryMode;
        }

        private void LoadConfigIntoBuffers()
        {
            _providerBuffer = configuration.Provider;
            _apiKeyBuffer = configuration.ApiKey;
            _openAiApiKeyBuffer = configuration.OpenAiApiKey;
            _openAiBaseUrlBuffer = configuration.OpenAiBaseUrl;
            _openAiModelBuffer = configuration.OpenAiModel;

            _maxTokensBuffer = configuration.MaxTokens > 0 ? configuration.MaxTokens : 1024;
            _aiNameBuffer = configuration.AIName;
            _letSystemPromptHandleAINameBuffer = configuration.LetSystemPromptHandleAIName;
            _addressingModeBuffer = configuration.AddressingMode;
            _customUserNameBuffer = configuration.CustomUserName;
            _systemPromptBuffer = configuration.SystemPrompt;
            _temperatureBuffer = configuration.Temperature;
            _companionModeBuffer = configuration.CompanionMode;
            _entwineCompanionNameBuffer = configuration.EntwineCompanionName;
            _minionToReplaceBuffer = configuration.MinionToReplace;
            _npcGlamourerDesignGuidBuffer = configuration.NpcGlamourerDesignGuid;
            _showPromptBuffer = configuration.ShowPrompt;
            _showThoughtsBuffer = configuration.ShowThoughts;
            _removeLineBreaksBuffer = configuration.RemoveLineBreaks;
            _showAdditionalInfoBuffer = configuration.ShowAdditionalInfo;
            _greetOnLoginBuffer = configuration.GreetOnLogin;
            _freshLoginBuffer = configuration.FreshLogin;
            _loginGreetingPromptBuffer = configuration.LoginGreetingPrompt;
            _enableHistoryBuffer = configuration.EnableConversationHistory;
            _conversationHistoryLimitBuffer = configuration.ConversationHistoryLimit;
            _enableAutoFallbackBuffer = configuration.EnableAutoFallback;
            _enableSearchEngineFallbackBuffer = configuration.EnableSearchEngineFallback;
            _useCustomColorsBuffer = configuration.UseCustomColors;
            _foregroundColorBuffer = configuration.ForegroundColor;
            _enableInGameContextBuffer = configuration.EnableInGameContext;
            _enableMimickingBuffer = configuration.EnableMimicking;
            _usePetNicknamesBuffer = configuration.UsePetNicknames;
            _disableAutomaticUiHideBuffer = configuration.DisableAutomaticUiHide;
            _disableCutsceneUiHideBuffer = configuration.DisableCutsceneUiHide;
            _disableGposeUiHideBuffer = configuration.DisableGposeUiHide;
            _disableUserUiHideBuffer = configuration.DisableUserUiHide;

            _saveChatToFileBuffer = configuration.SaveChatHistoryToFile;
            _sessionsToLoadBuffer = configuration.SessionsToLoad;
            _daysToKeepLogsBuffer = configuration.DaysToKeepLogs;

            _searchModeBuffer = configuration.SearchMode;
            _thinkModeBuffer = configuration.ThinkMode;

            _defaultModelProfileIndexBuffer = configuration.DefaultModelIndex;
            _thinkingModelProfileIndexBuffer = configuration.ThinkingModelIndex;
            _greetingModelProfileIndexBuffer = configuration.GreetingModelIndex;

            _isDevModeEnabled = configuration.IsDevModeEnabled;
        }

        public void UpdateCurrentProvider()
        {
            switch (configuration.Provider)
            {
                case AiProviderType.Gemini:
                    _currentProvider = new GeminiProvider(httpClient);
                    break;
                case AiProviderType.OpenAICompatible:
                    _currentProvider = new OpenAiProvider(httpClient);
                    break;
                default:
                    _currentProvider = new GeminiProvider(httpClient);
                    break;
            }
        }

        private void LoadAvailablePersonas()
        {
            if (!_personaFolder.Exists)
            {
                _personaFolder.Create();
            }
            var realFiles = _personaFolder.GetFiles("*.json")
                .Select(f => Path.GetFileNameWithoutExtension(f.Name))
                .ToList();

            _personaFiles = new List<string> { "<New Profile>" };
            _personaFiles.AddRange(realFiles);
        }

        private List<string> GetFilteredGlamourerDesigns()
        {
            if (string.IsNullOrWhiteSpace(_glamourerDesignFilter))
            {
                return _glamourerDesigns;
            }

            var filter = _glamourerDesignFilter.ToLowerInvariant();
            return _glamourerDesigns.Where(design => design.ToLowerInvariant().Contains(filter)).ToList();
        }

        private List<string> GetFilteredPersonaFiles()
        {
            if (string.IsNullOrWhiteSpace(_personaFileFilter))
            {
                return _personaFiles;
            }

            var filter = _personaFileFilter.ToLowerInvariant();
            return _personaFiles.Where(file => file.ToLowerInvariant().Contains(filter)).ToList();
        }

        private void LoadPersona(string profileName)
        {
            if (profileName == "<New Profile>")
            {
                var defaultPersona = new PersonaConfiguration();
                _aiNameBuffer = defaultPersona.AIName;
                _letSystemPromptHandleAINameBuffer = defaultPersona.LetSystemPromptHandleAIName;
                _addressingModeBuffer = defaultPersona.AddressingMode;
                _customUserNameBuffer = defaultPersona.CustomUserName;
                _systemPromptBuffer = defaultPersona.SystemPrompt;
                _temperatureBuffer = defaultPersona.Temperature;
                _companionModeBuffer = defaultPersona.CompanionMode;
                _entwineCompanionNameBuffer = defaultPersona.EntwineCompanionName;
                _minionToReplaceBuffer = defaultPersona.MinionToReplace;
                _npcGlamourerDesignGuidBuffer = defaultPersona.NpcGlamourerDesignGuid;

                _saveAsNameBuffer = "AI";

                UpdateGlamourerDesigns();

                PrintSystemMessage($"{_aiNameBuffer}>> New profile template loaded. Configure and save it.");
                return;
            }

            var filePath = Path.Combine(_personaFolder.FullName, profileName + ".json");
            if (!File.Exists(filePath)) return;

            try
            {
                var json = File.ReadAllText(filePath);
                var persona = PersonaConfiguration.FromJson(json);

                if (persona != null)
                {
                    _aiNameBuffer = persona.AIName;
                    _letSystemPromptHandleAINameBuffer = persona.LetSystemPromptHandleAIName;
                    _addressingModeBuffer = persona.AddressingMode;
                    _customUserNameBuffer = persona.CustomUserName;
                    _systemPromptBuffer = persona.SystemPrompt;
                    _temperatureBuffer = persona.Temperature;
                    _companionModeBuffer = persona.CompanionMode;
                    _entwineCompanionNameBuffer = persona.EntwineCompanionName;
                    _minionToReplaceBuffer = persona.MinionToReplace;
                    _npcGlamourerDesignGuidBuffer = persona.NpcGlamourerDesignGuid;

                    UpdateGlamourerDesigns();

                    PrintSystemMessage($"{_aiNameBuffer}>> Profile '{profileName}' loaded into config window. Press 'Save and Close' to apply.");
                }
            }
            catch (Exception ex)
            {
                Service.Log.Error(ex, $"Failed to load persona file: {profileName}");
            }
        }

        private void SavePersona(string fileName)
        {
            var persona = new PersonaConfiguration
            {
                AIName = string.IsNullOrWhiteSpace(_aiNameBuffer) ? "AI" : _aiNameBuffer,
                LetSystemPromptHandleAIName = _letSystemPromptHandleAINameBuffer,
                AddressingMode = _addressingModeBuffer,
                CustomUserName = string.IsNullOrWhiteSpace(_customUserNameBuffer) ? "Adventurer" : _customUserNameBuffer,
                SystemPrompt = _systemPromptBuffer,
                Temperature = _temperatureBuffer,
                CompanionMode = _companionModeBuffer,
                EntwineCompanionName = _entwineCompanionNameBuffer,
                MinionToReplace = _minionToReplaceBuffer,
                NpcGlamourerDesignGuid = _npcGlamourerDesignGuidBuffer
            };

            try
            {
                _personaFolder.Create();

                string filePath = Path.Combine(_personaFolder.FullName, fileName + ".json");

                var json = JsonConvert.SerializeObject(persona, Formatting.Indented);

                File.WriteAllText(filePath, json);

                LoadAvailablePersonas();
                _selectedPersonaIndex = _personaFiles.FindIndex(f => f.Equals(fileName, StringComparison.OrdinalIgnoreCase));

                PrintSystemMessage($"{_aiNameBuffer}>> Profile '{fileName}' saved successfully.");
            }
            catch (Exception ex)
            {
                Service.Log.Error(ex, $"Failed to save persona file: {fileName}");
                PrintSystemMessage($"{_aiNameBuffer}>> Error: Failed to save profile '{fileName}'. See /xllog for details.");
            }
        }

        private string ProcessTextAliases(string rawInput)
        {
            string processedInput = rawInput;

            var aliases = new Dictionary<string, string>
            {
                // Lodestone Aliases
                { "nalodestone", "https://na.finalfantasyxiv.com/lodestone/" },
                { "eulodestone", "https://eu.finalfantasyxiv.com/lodestone/" },
                { "frlodestone", "https://fr.finalfantasyxiv.com/lodestone/" },
                { "delodestone", "https://de.finalfantasyxiv.com/lodestone/" },
                { "jplodestone", "https://jp.finalfantasyxiv.com/lodestone/" },
                { "ffmaint", "https://eu.finalfantasyxiv.com/lodestone/news/category/2" },
            };

            foreach (var alias in aliases)
            {
                string pattern = $@"\b{Regex.Escape(alias.Key)}\b";
                processedInput = Regex.Replace(processedInput, pattern, alias.Value, RegexOptions.IgnoreCase);
            }

            return processedInput;
        }

        private List<Content> GetHistoryForPlayer(string playerName)
        {
            lock (_conversationCacheLock)
            {
                if (_conversationCache.TryGetValue(playerName, out var history))
                {
                    _conversationCacheLru.Remove(playerName);
                    _conversationCacheLru.Add(playerName);
                    SaveConversationHistoryToDisk();
                    return history;
                }

                if (_conversationCache.Count >= MaxConversationCacheSize)
                {
                    var lruPlayer = _conversationCacheLru[0];

                    _conversationCache.Remove(lruPlayer);
                    _conversationCacheLru.RemoveAt(0);
                    Service.Log.Info($"Conversation cache full. Evicting history for '{lruPlayer}'.");
                }

                var newHistory = new List<Content>
                {
                    new Content { Role = "user", Parts = new List<Part> { new Part { Text = GetSystemPrompt(playerName) } } },
                    new Content { Role = "model", Parts = new List<Part> { new Part { Text = $"Understood. I am {_aiNameBuffer}. I will follow all instructions." } } }
                };

                _conversationCache[playerName] = newHistory;
                _conversationCacheLru.Add(playerName);

                Service.Log.Info($"No history found for '{playerName}'. Created a new conversation cache entry.");

                SaveConversationHistoryToDisk();

                return newHistory;
            }
        }

        private void InitializeConversation()
        {
            lock (_conversationCacheLock)
            {
                _conversationCache.Clear();
                _conversationCacheLru.Clear();
                _currentRpPartnerName = string.Empty;
                ClearConversationHistoryOnDisk();
                Service.Log.Info("All conversation histories have been reset.");
            }
        }

        private void SaveConversationHistoryToDisk()
        {
            try
            {
                lock (_conversationCacheLock)
                {
                    if (_conversationHistoryFolder == null)
                    {
                        _conversationHistoryFolder = new DirectoryInfo(Path.Combine(Service.PluginInterface.GetPluginConfigDirectory(), "ConversationHistory"));
                    }

                    if (!_conversationHistoryFolder.Exists)
                    {
                        _conversationHistoryFolder.Create();
                    }

                    var savedData = new SavedConversationCache
                    {
                        LruKeys = new List<string>(_conversationCacheLru),
                        Cache = new Dictionary<string, List<Content>>(_conversationCache)
                    };

                    string json = JsonConvert.SerializeObject(savedData, Formatting.Indented);
                    string historyFilePath = Path.Combine(_conversationHistoryFolder.FullName, "history.json");
                    string tempFilePath = Path.Combine(_conversationHistoryFolder.FullName, "history.json.tmp");

                    File.WriteAllText(tempFilePath, json);
                    File.Move(tempFilePath, historyFilePath, true);
                }
            }
            catch (Exception ex)
            {
                Service.Log.Error($"Failed to save conversation history to disk: {ex.Message}");
            }
        }

        private void LoadConversationHistoryFromDisk()
        {
            lock (_conversationCacheLock)
            {
                try
                {
                    if (_conversationHistoryFolder == null)
                    {
                        _conversationHistoryFolder = new DirectoryInfo(Path.Combine(Service.PluginInterface.GetPluginConfigDirectory(), "ConversationHistory"));
                    }

                    if (!_conversationHistoryFolder.Exists)
                    {
                        _conversationHistoryFolder.Create();
                    }

                    string historyFilePath = Path.Combine(_conversationHistoryFolder.FullName, "history.json");
                    if (!File.Exists(historyFilePath))
                    {
                        Service.Log.Info("No saved conversation history found on disk.");
                        _conversationCache.Clear();
                        _conversationCacheLru.Clear();
                        _currentRpPartnerName = string.Empty;
                        return;
                    }

                    string json = File.ReadAllText(historyFilePath);
                    var savedData = JsonConvert.DeserializeObject<SavedConversationCache>(json);

                    if (savedData != null && savedData.Cache != null)
                    {
                        _conversationCache.Clear();
                        foreach (var kvp in savedData.Cache)
                        {
                            _conversationCache[kvp.Key] = kvp.Value ?? new List<Content>();
                        }

                        _conversationCacheLru.Clear();
                        if (savedData.LruKeys != null)
                        {
                            foreach (var key in savedData.LruKeys)
                            {
                                if (_conversationCache.ContainsKey(key) && !_conversationCacheLru.Contains(key))
                                {
                                    _conversationCacheLru.Add(key);
                                }
                            }
                        }

                        foreach (var key in _conversationCache.Keys)
                        {
                            if (!_conversationCacheLru.Contains(key))
                            {
                                _conversationCacheLru.Add(key);
                            }
                        }

                        Service.Log.Info($"Loaded conversation history from disk ({_conversationCache.Count} entries).");
                    }
                    else
                    {
                        _conversationCache.Clear();
                        _conversationCacheLru.Clear();
                        _currentRpPartnerName = string.Empty;
                    }
                }
                catch (Exception ex)
                {
                    Service.Log.Error($"Failed to load conversation history from disk: {ex.Message}");
                    _conversationCache.Clear();
                    _conversationCacheLru.Clear();
                    _currentRpPartnerName = string.Empty;
                }
            }
        }

        private void ClearConversationHistoryOnDisk()
        {
            try
            {
                lock (_conversationCacheLock)
                {
                    if (_conversationHistoryFolder == null)
                    {
                        _conversationHistoryFolder = new DirectoryInfo(Path.Combine(Service.PluginInterface.GetPluginConfigDirectory(), "ConversationHistory"));
                    }

                    if (_conversationHistoryFolder.Exists)
                    {
                        string historyFilePath = Path.Combine(_conversationHistoryFolder.FullName, "history.json");
                        if (File.Exists(historyFilePath))
                        {
                            File.Delete(historyFilePath);
                        }

                        string tempFilePath = Path.Combine(_conversationHistoryFolder.FullName, "history.json.tmp");
                        if (File.Exists(tempFilePath))
                        {
                            File.Delete(tempFilePath);
                        }
                    }
                    Service.Log.Info("Conversation history on disk cleared.");
                }
            }
            catch (Exception ex)
            {
                Service.Log.Error($"Failed to clear conversation history on disk: {ex.Message}");
            }
        }

        private void PrintMessageToChat(string message)
        {
            var seStringBuilder = new SeStringBuilder();
            var foreground = configuration.ForegroundColor;

            if (!configuration.UseCustomColors || configuration.ForegroundColor.W < 0.05f)
            {
                seStringBuilder.AddUiForeground($"{message}", 576);
            }
            else
            {
                seStringBuilder.Add(new Utils.ColorPayload(new Vector3(foreground.X, foreground.Y, foreground.Z)));
                seStringBuilder.AddText(message);
                seStringBuilder.Add(new Utils.ColorEndPayload());
            }

            Service.ChatGui.Print(seStringBuilder.Build());
        }

        private void PrintSystemMessage(string message)
        {
            var seStringBuilder = new SeStringBuilder();

            seStringBuilder.AddUiForeground($"{message}", 540);

            Service.ChatGui.Print(seStringBuilder.Build());
        }

        private void OpenChatWindow()
        {
            _drawChatWindow = true;
        }

        private static unsafe uint? GetCompanionOwnerId(IGameObject gameObject)
        {
            if (gameObject.ObjectKind != ObjectKind.Companion)
                return null;

            var companion = (Companion*)gameObject.Address;
            return companion->CompanionOwnerId;
        }

        private IGameObject? GetMyMinion()
        {
            if (configuration.CompanionMode != CompanionMode.Minion || string.IsNullOrEmpty(configuration.MinionToReplace) || Service.ObjectTable.LocalPlayer == null)
                return null;

            return Service.ObjectTable.FirstOrDefault(o =>
                o.ObjectKind == ObjectKind.Companion &&
                o.Name.TextValue.Contains(configuration.MinionToReplace) &&
                GetCompanionOwnerId(o) == Service.ObjectTable.LocalPlayer.EntityId);
        }

        private static EntwinePluginState GetEntwinePluginState()
        {
            try
            {
                var plugin = Service.PluginInterface.InstalledPlugins
                    .FirstOrDefault(p => string.Equals(p.InternalName, "Entwine", StringComparison.OrdinalIgnoreCase));

                if (plugin == null)
                    return EntwinePluginState.NotInstalled;

                return plugin.IsLoaded ? EntwinePluginState.Enabled : EntwinePluginState.Disabled;
            }
            catch (Exception ex)
            {
                Service.Log.Error(ex, "Failed to check Entwine plugin state");
                return EntwinePluginState.NotInstalled;
            }
        }

        private IGameObject? GetMyEntwineCompanion()
        {
            if (configuration.CompanionMode != CompanionMode.Entwine || string.IsNullOrWhiteSpace(configuration.EntwineCompanionName) || Service.ObjectTable.LocalPlayer == null)
                return null;

            var companionName = configuration.EntwineCompanionName;
            var localPlayer = Service.ObjectTable.LocalPlayer;

            // Entwine companion detection use companion name plus the fake Pc identity (entity id E0000000, level 0, home world 65535).
            return Service.ObjectTable.FirstOrDefault(o =>
                o.ObjectKind == ObjectKind.Pc &&
                o.EntityId == EntwineCompanionEntityId &&
                o.GameObjectId != localPlayer.GameObjectId &&
                string.Equals(o.Name.TextValue, companionName, StringComparison.OrdinalIgnoreCase) &&
                o is IPlayerCharacter player &&
                player.Level == 0 &&
                player.HomeWorld.RowId == FakePlayerHomeWorldRowId);
        }

        private bool IsEntwineWorldSettled()
        {
            if (!Service.ClientState.IsLoggedIn || Service.ObjectTable.LocalPlayer == null || Service.ClientState.IsGPosing)
                return false;

            return !Service.Condition[ConditionFlag.OccupiedInCutSceneEvent]
                && !Service.Condition[ConditionFlag.WatchingCutscene]
                && !Service.Condition[ConditionFlag.WatchingCutscene78]
                && !Service.Condition[ConditionFlag.BetweenAreas]
                && !Service.Condition[ConditionFlag.BetweenAreas51];
        }

        private void MarkEntwineCompanionManuallyDismissed()
        {
            if (configuration.EntwineCompanionManuallyDismissed)
                return;

            configuration.EntwineCompanionManuallyDismissed = true;
            configuration.Save();
        }

        private void ClearEntwineCompanionManuallyDismissed()
        {
            if (!configuration.EntwineCompanionManuallyDismissed)
                return;

            configuration.EntwineCompanionManuallyDismissed = false;
            configuration.Save();
            Service.Log.Info("[Companion] Entwine companion is summoned again; auto summon re-enabled.");
        }

        private async Task AutoSummonEntwineOnLoginAsync(CancellationToken token)
        {
            try
            {
                long deadline = Environment.TickCount64 + 45000;
                while (!token.IsCancellationRequested && Environment.TickCount64 < deadline)
                {
                    if (configuration.CompanionMode != CompanionMode.Entwine
                        || string.IsNullOrWhiteSpace(configuration.EntwineCompanionName)
                        || configuration.EntwineCompanionManuallyDismissed)
                        return;

                    bool ready = false;
                    await Service.Framework.RunOnFrameworkThread(() =>
                    {
                        ready = IsEntwineWorldSettled() && GetEntwinePluginState() == EntwinePluginState.Enabled;
                    });

                    if (!ready)
                    {
                        await Task.Delay(500, token);
                        continue;
                    }

                    bool companionIsActive = false;
                    await Service.Framework.RunOnFrameworkThread(() => companionIsActive = GetMyEntwineCompanion() != null);
                    if (companionIsActive)
                        return;

                    if (configuration.CompanionMode != CompanionMode.Entwine
                        || string.IsNullOrWhiteSpace(configuration.EntwineCompanionName)
                        || configuration.EntwineCompanionManuallyDismissed)
                        return;

                    string companionName = configuration.EntwineCompanionName;
                    Service.Log.Info($"[Auto Summon] Summoning Entwine companion '{companionName}' on login.");
                    await Service.Framework.RunOnFrameworkThread(() => Chat.SendMessage($"/entwine summon {companionName}"));
                    return;
                }

                Service.Log.Warning("[Auto Summon] Entwine was not ready in time; login auto summon skipped.");
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Service.Log.Error(ex, "Failed to auto summon Entwine companion on login.");
            }
        }

        private void PrintEntwineUnavailableMessage(EntwinePluginState state)
        {
            if (state == EntwinePluginState.NotInstalled)
            {
                PrintSystemMessage($"{_aiNameBuffer}>> Entwine is not installed. Please install it first: {EntwineDownloadUrl}");
            }
            else if (state == EntwinePluginState.Disabled)
            {
                PrintSystemMessage($"{_aiNameBuffer}>> Entwine is installed but not enabled. Please enable it first.");
            }
        }

        private void RevertTrackedMinion()
        {
            if (_glamouredMinionObjectId != 0)
            {
                var oldMinion = Service.ObjectTable.FirstOrDefault(o => o.GameObjectId == _glamouredMinionObjectId);
                if (oldMinion != null)
                {
                    _glamourerManager.Revert(oldMinion);
                }
                _glamouredMinionObjectId = 0;
                _lastAppliedDesignGuid = Guid.Empty;

                _minionNamingManager.ClearNaming();
            }
        }

        public void DisableUiHide()
        {
            Service.PluginInterface.UiBuilder.DisableAutomaticUiHide = _disableAutomaticUiHideBuffer;
            Service.PluginInterface.UiBuilder.DisableCutsceneUiHide = _disableCutsceneUiHideBuffer;
            Service.PluginInterface.UiBuilder.DisableGposeUiHide = _disableGposeUiHideBuffer;
            Service.PluginInterface.UiBuilder.DisableUserUiHide = _disableUserUiHideBuffer;
        }

        public void Dispose()
        {
            _entwineAutoSummonCts?.Cancel();
            _entwineAutoSummonCts = null;
            _glamouredMinionObjectId = 0;
            _lastAppliedDesignGuid = Guid.Empty;
            _minionNamingManager.ClearNaming();
            SaveCurrentSessionLog();

            _emoteMimickingManager?.Dispose();
            _minionNamingManager?.Dispose();

            ECommonsMain.Dispose();
            Service.CommandManager.RemoveHandler(commandName);
            Service.CommandManager.RemoveHandler("/aicfg");
            Service.CommandManager.RemoveHandler("/aiset");
            Service.CommandManager.RemoveHandler("/aichat");
            Service.CommandManager.RemoveHandler("/aiclear");
            Service.CommandManager.RemoveHandler("/aihistory");
            Service.CommandManager.RemoveHandler("/aicontext");
            Service.CommandManager.RemoveHandler("/aisummon");
            Service.CommandManager.RemoveHandler("/aisearch");
            Service.CommandManager.RemoveHandler("/aithink");
            Service.CommandManager.RemoveHandler("/aifresh");
            Service.CommandManager.RemoveHandler("/aiwhisper");
            Service.CommandManager.RemoveHandler("/aidev");
            Service.CommandManager.RemoveHandler("/ainormal");
            Service.CommandManager.RemoveHandler("/aimode");
            Service.CommandManager.RemoveHandler("/aialias");
            Service.CommandManager.RemoveHandler("/aihelp");

            Service.PluginInterface.UiBuilder.Draw -= DrawConfiguration;
            Service.PluginInterface.UiBuilder.Draw -= DrawChatWindow;
            Service.PluginInterface.UiBuilder.Draw -= DrawAutoRpWindow;
            Service.PluginInterface.UiBuilder.OpenMainUi -= OpenChatWindow;
            Service.PluginInterface.UiBuilder.OpenConfigUi -= OpenConfig;

            Service.Framework.Update -= OnFrameworkUpdate;

            Service.ClientState.Login -= OnLogin;
            Service.ClientState.Logout -= OnLogout;
            Service.ChatGui.ChatMessage -= OnChatMessage;

            _drawConfigWindow = false;
            _drawChatWindow = false;
            _drawAutoRpWindow = false;
        }
    }
}
