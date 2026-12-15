using Dalamud.Configuration;
using Dalamud.Plugin;
using System.Collections.Generic;
using System.Numerics;
using XIVAICompanion.Providers;

namespace XIVAICompanion.Configurations
{
    public class Configuration : IPluginConfiguration
    {
        public int Version { get; set; }

        // Provider Settings
        public AiProviderType Provider { get; set; } = AiProviderType.Gemini;

        // Model Profiles
        public List<ModelProfile> ModelProfiles { get; set; } = new();
        public int DefaultModelIndex { get; set; } = -1;
        public int ThinkingModelIndex { get; set; } = -1;
        public int GreetingModelIndex { get; set; } = -1;

        // Gemini Settings (Legacy/Backwards Compatibility or Global)
        public string ApiKey { get; set; } = "";
        public string AImodel { get; set; } = "gemini-3.8-flash";

        // OpenAI Settings (Legacy/Backwards Compatibility or Global)
        public string OpenAiApiKey { get; set; } = "";
        public string OpenAiBaseUrl { get; set; } = "https://api.openai.com/v1";
        public string OpenAiModel { get; set; } = "gpt-6.1-sol";

        // General AI Settings
        public int MaxTokens { get; set; } = 1024;

        // Persona Settings
        public string AIName { get; set; } = "AI";
        public bool LetSystemPromptHandleAIName { get; set; } = false;
        public int AddressingMode { get; set; } = 0;
        public string CustomUserName { get; set; } = "Adventurer";
        public string SystemPrompt { get; set; } = "";
        public float Temperature { get; set; } = 1.0f;
        public CompanionMode CompanionMode { get; set; } = CompanionMode.None;
        public string EntwineCompanionName { get; set; } = string.Empty;
        public bool EntwineCompanionManuallyDismissed { get; set; } = false;
        public string MinionToReplace { get; set; } = string.Empty;
        public string NpcGlamourerDesignGuid { get; set; } = string.Empty;

        // Behavior Settings
        public bool GreetOnLogin { get; set; } = true;
        public string LoginGreetingPrompt { get; set; } = "I'm back to Eorzea, please greet me.";
        public bool EnableConversationHistory { get; set; } = true;
        public int ConversationHistoryLimit { get; set; } = 10;
        public bool FreshLogin { get; set; } = true;
        public bool EnableAutoFallback { get; set; } = true;
        public bool EnableSearchEngineFallback { get; set; } = true;
        public bool EnableInGameContext { get; set; } = true;
        public bool EnableMimicking { get; set; } = true;
        public bool UsePetNicknames { get; set; } = false;
        public bool DisableAutomaticUiHide { get; set; } = false;
        public bool DisableCutsceneUiHide { get; set; } = false;
        public bool DisableGposeUiHide { get; set; } = false;
        public bool DisableUserUiHide { get; set; } = false;

        // Chat Log Display Settings
        public bool ShowPrompt { get; set; } = true;
        public bool ShowThoughts { get; set; } = false;
        public bool RemoveLineBreaks { get; set; } = true;
        public bool ShowAdditionalInfo { get; set; } = false;
        public bool UseCustomColors { get; set; } = false;
        public Vector4 ForegroundColor { get; set; } = new Vector4(0.9f, 0.9f, 0.9f, 1.0f);

        // Chat Window Settings
        public bool SaveChatHistoryToFile { get; set; } = false;
        public int SessionsToLoad { get; set; } = 1;
        public int DaysToKeepLogs { get; set; } = 30;

        //Auto RP Settings
        public AutoRpConfiguration AutoRpConfig { get; set; } = new();

        // Mode Toggles
        public bool SearchMode { get; set; } = false;
        public bool ThinkMode { get; set; } = false;

        public bool IsDevModeEnabled { get; set; } = false;

        private IDalamudPluginInterface pluginInterface = null!;

        public void Initialize(IDalamudPluginInterface pInterface)
        {
            pluginInterface = pInterface;

            if (Version < 1)
            {
                if (string.IsNullOrWhiteSpace(MinionToReplace))
                    CompanionMode = CompanionMode.None;
                else
                    CompanionMode = CompanionMode.Minion;

                Version = 1;
            }

            if (MinionToReplace == null) MinionToReplace = string.Empty;
            if (EntwineCompanionName == null) EntwineCompanionName = string.Empty;

            if (ModelProfiles != null)
            {
                foreach (var profile in ModelProfiles)
                {                    
                    if (profile.ExaApiKey == null) profile.ExaApiKey = string.Empty;
                    if (profile.FirecrawlApiKey == null) profile.FirecrawlApiKey = string.Empty;
                    if (profile.ParallelApiKey == null) profile.ParallelApiKey = string.Empty;                    
                    if (profile.TavilyApiKey == null) profile.TavilyApiKey = string.Empty;
                }
            }
        }

        public void Save()
        {
            pluginInterface.SavePluginConfig(this);
        }
    }
}