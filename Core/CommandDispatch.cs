using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// A1 · 命令下发统一网关（CAD-free 纯函数，不引用任何 AutoCAD 类型）。
    /// Ribbon / 面板 / 诊断工具 / 线型加载四条入口共用本函数，把命令串规范成
    /// AutoCAD 全局 + 非本地化前缀 "._"，避免用户重定义同名命令时劫持本插件。
    /// 前缀只作用于命令名；参数、换行与路径引号由调用方原样保留。
    /// </summary>
    public static class CommandDispatch
    {
        public const string GlobalPrefix = "._";

        /// <summary>
        /// 把命令串规范为 "._CMD" 形式。已带 . / _ / ._ 前缀的先剥离再统一，
        /// 保证幂等；null / 空白命令返回空串，调用方据此跳过下发。
        /// </summary>
        public static string NormalizeForSend(string command)
        {
            if (string.IsNullOrWhiteSpace(command)) return "";
            string s = command.TrimStart();
            int i = 0;
            while (i < s.Length && (s[i] == '.' || s[i] == '_')) i++;
            s = s.Substring(i);
            return s.Length == 0 ? "" : GlobalPrefix + s;
        }

        /// <summary>判断命令串是否已经是可直接下发的全局命令形式。</summary>
        public static bool IsGlobalized(string command)
        {
            if (string.IsNullOrWhiteSpace(command)) return false;
            string s = command.TrimStart();
            return s.StartsWith(GlobalPrefix, StringComparison.Ordinal) && s.Length > GlobalPrefix.Length;
        }
    }
}
