using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 阶段 0 设计 / 阶段 4 落地 · 现场加载态可观测单一真源。
    ///
    /// 历史问题（R1/R8 / V359 第 6 节 / V360 用户反馈）：
    /// CAD 会话内存驻留旧 DLL、界面显示标记写死 V3.45.0、对外版本 3.39.0 与迭代号脱钩，
    /// 导致「修复未生效」与「加载态未更新」被反复误判为业务 BUG。
    ///
    /// 本类提供：
    /// 1. 版本三元组单一真源（界面显示标记沿用用户已确认口径，不擅自升级）；
    /// 2. 运行时对 Assembly.Location 计算 MD5（绝不写死常量，吸取 A01 教训），
    ///    文件被 CAD 占用时用 FileShare.ReadWrite 只读打开，不锁文件；
    /// 3. 结构化 [BOOT] 日志行，使 CAD 内存版本可从 %TEMP%\CadSectionTool.log 直接读出。
    ///
    /// 不引用 AutoCAD / WinForms 类型，可链接进纯逻辑单元测试实跑。
    /// </summary>
    public static class RuntimeBootFingerprint
    {
        /// <summary>Autoloader / 交付包对外版本。</summary>
        public const string ExternalVersion = "3.39.0";

        /// <summary>界面标题显示标记（用户已拍板保持不变）。</summary>
        public const string DisplayMarker = "V3.45.0";

        /// <summary>当前内部迭代标记。</summary>
        public const string Iteration = "V362";

        public const string Unavailable = "UNAVAILABLE";

        /// <summary>运行时计算磁盘 DLL 的 MD5；路径不存在或被独占时返回 UNAVAILABLE。</summary>
        public static string ComputeMd5(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return Unavailable;
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var md5 = MD5.Create())
                {
                    byte[] hash = md5.ComputeHash(fs);
                    var sb = new System.Text.StringBuilder(hash.Length * 2);
                    for (int i = 0; i < hash.Length; i++)
                        sb.Append(hash[i].ToString("X2", CultureInfo.InvariantCulture));
                    return sb.ToString();
                }
            }
            catch (System.Exception) { return Unavailable; }
        }

        /// <summary>结构化启动指纹行；所有空值统一回落 UNAVAILABLE，便于日志比对。</summary>
        public static string Format(string externalVersion, string marker, string iteration,
            string dllMd5, string dllPath, string cadVersion)
        {
            return "[BOOT] version=external:" + Norm(externalVersion) +
                   ",marker:" + Norm(marker) +
                   ",iteration:" + Norm(iteration) +
                   " | dll_md5=" + Norm(dllMd5) +
                   " | dll_path=" + Norm(dllPath) +
                   " | cad=" + Norm(cadVersion);
        }

        public static string Current(string dllPath, string cadVersion)
        {
            return Format(ExternalVersion, DisplayMarker, Iteration,
                ComputeMd5(dllPath), dllPath, cadVersion);
        }

        private static string Norm(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? Unavailable : value.Trim();
        }
    }
}
