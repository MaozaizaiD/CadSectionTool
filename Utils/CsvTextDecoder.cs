using System;
using System.Reflection;
using System.Text;

namespace CadSectionTool.Utils
{
    /// <summary>
    /// R2/P1-14 · CSV 文本编码识别单一真源。
    /// 旧的三处 Decode() 只认 UTF-8 BOM / UTF-8 / Encoding.Default：
    /// ① Excel「Unicode 文本」导出的 UTF-16 LE（FF FE）被当非法 UTF-8，再经
    ///    Encoding.Default(GBK) 解成乱码，表头识别全失败；
    /// ② 英文系统 ACP=1252 时打开 GBK 中文 CSV 必然乱码。
    /// 本类按 BOM 显式判定，严格 UTF-8 失败后显式回落 GBK(936)，不依赖系统区域设置。
    /// CAD-free 纯函数，可直接链接进确定性单测。
    /// </summary>
    public static class CsvTextDecoder
    {
        private static bool _providerRegistered;

        /// <summary>把原始字节解码为 CSV 文本，自动识别 UTF-16 LE/BE、UTF-8 BOM、UTF-8、GBK。</summary>
        public static string Decode(byte[] raw)
        {
            if (raw == null || raw.Length == 0) return "";

            // UTF-16 LE / BE：Excel「另存为 → Unicode 文本」的常见产物。
            if (raw.Length >= 2 && raw[0] == 0xFF && raw[1] == 0xFE)
                return Encoding.Unicode.GetString(raw, 2, raw.Length - 2);
            if (raw.Length >= 2 && raw[0] == 0xFE && raw[1] == 0xFF)
                return Encoding.BigEndianUnicode.GetString(raw, 2, raw.Length - 2);

            // UTF-8 BOM：显式剥掉 BOM，用严格解码避免静默替换。
            if (raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF)
            {
                try { return new UTF8Encoding(false, true).GetString(raw, 3, raw.Length - 3); }
                catch (DecoderFallbackException) { return new UTF8Encoding(false).GetString(raw, 3, raw.Length - 3); }
            }

            // 无 BOM：先严格 UTF-8（合法中文 UTF-8 不产生 U+FFFD）。
            try
            {
                string utf8 = new UTF8Encoding(false, true).GetString(raw);
                if (utf8.IndexOf('\uFFFD') < 0) return utf8;
            }
            catch (DecoderFallbackException) { /* 落到 GBK */ }

            // 严格 UTF-8 失败 → 显式 GBK(936)，不依赖 Encoding.Default（随系统区域变化）。
            try
            {
                RegisterCodePages();
                Encoding gbk = Encoding.GetEncoding(936);
                string gb = gbk.GetString(raw);
                if (gb.IndexOf('\uFFFD') < 0) return gb;
            }
            catch (System.Exception) { /* 平台无 GBK：落到宽松 UTF-8 */ }

            return new UTF8Encoding(false).GetString(raw);
        }

        /// <summary>
        /// .NET Core/8 默认未注册代码页提供程序。用反射按需注册，
        /// 避免在 net48 目标新增包引用（net48 自带 GBK，注册为 no-op）。
        /// </summary>
        private static void RegisterCodePages()
        {
            if (_providerRegistered) return;
            _providerRegistered = true;
            try
            {
                Type t = Type.GetType("System.Text.CodePagesEncodingProvider, System.Text.Encoding.CodePages");
                if (t == null) return;
                object provider = Activator.CreateInstance(t);
                MethodInfo m = typeof(Encoding).GetMethod("RegisterProvider", new[] { typeof(EncodingProvider) });
                if (m != null) m.Invoke(null, new[] { provider });
            }
            catch (System.Exception) { /* 注册失败不影响主流程 */ }
        }
    }
}
