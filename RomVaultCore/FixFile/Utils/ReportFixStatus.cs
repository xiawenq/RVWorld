using RomVaultCore.RvDB;

namespace RomVaultCore.FixFile.Utils
{
    public static partial class FixFileUtils
    {
        internal static void ReportFixStatus(RvFile file)
        {
            string diagnostic = $"Error in Fix Rom Status {file.RepStatus} : {file.DatStatus} : {file.GotStatus}";
            ReportError.SendAndShowLocalized(diagnostic, CoreText.Format("FixRomStatusError", file.RepStatus, file.DatStatus, file.GotStatus));
        }
    }
}
