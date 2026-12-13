using System.Collections.Generic;

namespace RomVaultCore
{
    /// <summary>配置中被移除的重复规则；路径保持原样供界面或命令行展示。</summary>
    public sealed class SettingsDiagnostics
    {
        public List<string> DuplicateDatRules { get; } = new List<string>();
        public List<string> DuplicateDirMappings { get; } = new List<string>();

        public bool HasDatDuplicates => DuplicateDatRules.Exists(path => !string.IsNullOrWhiteSpace(path));
        public bool HasDirDuplicates => DuplicateDirMappings.Exists(path => !string.IsNullOrWhiteSpace(path));
        public bool HasDuplicates => HasDatDuplicates || HasDirDuplicates;

        public string ToEnglishMessage()
        {
            if (!HasDuplicates)
                return "";

            string message = "Multiple DAT rules / directory mappings exist for the following paths:\n\n";
            if (HasDatDuplicates)
                message += "DAT Rules:\n" + string.Join("\n", DuplicateDatRules) + "\n\n\n";
            if (HasDirDuplicates)
                message += "Directory Mappings:\n" + string.Join("\n", DuplicateDirMappings) + "\n\n\n";
            return message + "The first instance of any duplicate rule will be used. Unused duplicates will be removed on the next configuration save.";
        }
    }
}
