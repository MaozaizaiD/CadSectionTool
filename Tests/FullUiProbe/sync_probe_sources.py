# -*- coding: utf-8 -*-
"""从产品 UI 源码生成探针副本。

只有两个窗体的构造函数必须访问 AutoCAD 活动文档，探针进程没有图形数据库。
这里做「逐字复制 + 精确替换少量 CAD 上下文读取」，控件定义、字段初始化器、
布局代码、事件接线全部保持产品原样，避免用仿制控件做假验证。
每次产品源码变更后必须重跑本脚本，再编译 FullUiProbe.csproj。
"""
import os
import sys

sys.stdout.reconfigure(encoding="utf-8")

PROJ = r"D:\TRAE\CADPM_C#\CadSectionTool"
HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, "Src")
os.makedirs(SRC, exist_ok=True)

# (产品相对路径, 副本文件名, [(原文, 替换文), ...])
SPECS = [
    ("UI/MainPaletteForm.cs", "MainPaletteForm.probe.cs", [
        (
            """            _sessionKey = CadSectionTool.Commands.SectionToolCommand.SessionKeyOf(GetDoc());
            CadSectionTool.Core.SectionSession.SetSettingsVersion(
                _sessionKey, SettingsService.Instance.Version);
            // A2 · 文档切换时按文档重建会话，不再把上一张图的「已预览 / 已出图」带过来。
            AcadApp.DocumentManager.DocumentActivated += OnDocumentActivated;
""",
            """            // [FullUiProbe] 探针进程没有 AutoCAD 活动文档：会话键固定为空串，
            // 文档切换事件订阅跳过。其余构造步骤与控件定义逐字保持产品源码。
            _sessionKey = "";
            CadSectionTool.Core.SectionSession.SetSettingsVersion(
                _sessionKey, SettingsService.Instance.Version);
""",
        ),
        (
            """        private Document GetDoc()
        {
            return AcadApp.DocumentManager.MdiActiveDocument;
        }
""",
            """        private Document GetDoc()
        {
            // [FullUiProbe] 无 AutoCAD 进程时构造 DocumentCollection 会抛 NRE。
            // 返回 null，产品的 SessionKeyOf(null) 自行回退到 NoDocumentKey。
            return null;
        }
""",
        ),
    ]),
    ("UI/EditDataForm.cs", "EditDataForm.probe.cs", [
        (
            """        private bool EnsureCadContext()
        {
            if (_doc != null && !_doc.IsDisposed && _db != null && _ed != null) return true;
            Document doc;
            if (!AcadDialogHelper.TryGetActiveDocument(out doc)) return false;
            _doc = doc;
            _db = doc.Database;
            _ed = doc.Editor;
            return true;
        }
""",
            """        private bool EnsureCadContext()
        {
            // [FullUiProbe] 探针进程没有图形数据库：保留空引用，渲染路径不访问它们。
            _doc = null;
            _db = null;
            _ed = null;
            return false;
        }
""",
        ),
    ]),
]


def main():
    total = 0
    for rel, out, pairs in SPECS:
        p = os.path.join(PROJ, rel.replace("/", os.sep))
        text = open(p, encoding="utf-8-sig").read()
        for old, new in pairs:
            count = text.count(old)
            if count != 1:
                raise SystemExit("替换未命中或重复: %s count=%d :: %r" % (rel, count, old[:70]))
            text = text.replace(old, new, 1)
            total += 1
        dst = os.path.join(SRC, out)
        # 幂等写入：内容未变时不落盘，避免每次 selfcheck 都刷新 .probe.cs 的 mtime，
        # 导致 FullUiProbe.exe 被误判过期而触发重编（本机 dotnet CLI 间歇性 0xC0000005）。
        changed = True
        if os.path.isfile(dst):
            try:
                with open(dst, "r", encoding="utf-8") as fh:
                    changed = (fh.read() != text)
            except Exception:
                changed = True
        if changed:
            with open(dst, "w", encoding="utf-8") as fh:
                fh.write(text)
            print("SYNC %-32s %7d chars" % (out, len(text)))
        else:
            print("SYNC %-32s %7d chars (unchanged, skipped)" % (out, len(text)))
    print("SYNC_DONE replacements=%d" % total)


if __name__ == "__main__":
    main()
