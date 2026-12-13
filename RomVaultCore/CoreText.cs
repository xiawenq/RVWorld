using System.Globalization;
using System.Resources;
using Compress;

namespace RomVaultCore
{
    /// <summary>核心进度与错误文本；命令行默认使用英文，界面在启动时显式选择语言。</summary>
    public static class CoreText
    {
        private static readonly ResourceManager Resources = new ResourceManager("RomVaultCore.CoreText", typeof(CoreText).Assembly);
        private static CultureInfo _uiCulture = CultureInfo.GetCultureInfo("en");

        public static CultureInfo UICulture
        {
            get => _uiCulture;
            set => _uiCulture = value ?? CultureInfo.GetCultureInfo("en");
        }

        public static string Get(string key)
        {
            return Resources.GetString(key, UICulture) ?? key;
        }

        public static string Format(string key, params object[] values)
        {
            return string.Format(CultureInfo.CurrentCulture, Get(key), values);
        }

        public static string ArchiveError(ZipReturn result)
        {
            if (result == ZipReturn.ZipGood)
                return "";
            return Resources.GetString("ArchiveError_" + result, UICulture) ?? CompressUtils.ZipErrorMessageText(result);
        }
    }
}
