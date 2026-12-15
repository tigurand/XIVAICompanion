using Newtonsoft.Json.Linq;

namespace XIVAICompanion.Configurations
{
    public enum CompanionMode
    {
        None = 0,
        Minion = 1,
        Entwine = 2
    }

    public class PersonaConfiguration
    {
        public string AIName { get; set; } = "AI";
        public bool LetSystemPromptHandleAIName { get; set; } = false;
        public int AddressingMode { get; set; } = 0;
        public string CustomUserName { get; set; } = "Adventurer";
        public string SystemPrompt { get; set; } = "";
        public float Temperature { get; set; } = 1.0f;
        public CompanionMode CompanionMode { get; set; } = CompanionMode.None;
        public string EntwineCompanionName { get; set; } = string.Empty;
        public string MinionToReplace { get; set; } = string.Empty;
        public string NpcGlamourerDesignGuid { get; set; } = string.Empty;

        public static PersonaConfiguration FromJson(string json)
        {
            var obj = JObject.Parse(json);
            var persona = obj.ToObject<PersonaConfiguration>() ?? new PersonaConfiguration();

            if (obj["CompanionMode"] == null)
            {
                persona.CompanionMode = string.IsNullOrWhiteSpace(persona.MinionToReplace)
                    ? CompanionMode.None
                    : CompanionMode.Minion;
            }

            if (persona.MinionToReplace == null) persona.MinionToReplace = string.Empty;
            if (persona.EntwineCompanionName == null) persona.EntwineCompanionName = string.Empty;

            return persona;
        }
    }
}
