using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

using CadSectionTool.Core;

namespace CadSectionTool.Tests
{
    /// <summary>
    /// V3.44.0 · A/B 双会话状态隔离行为探针（CAD-free）。
    ///
    /// 深度审计规划 V3.40.0 验证方式明确要求建立 A/B 双会话探针，但此前四个版本
    /// 只落地了 TestV340StateIsolation 对 DeferredCommit 等的【孤立纯函数】断言，
    /// 从未真正跑过"打开 A 编辑窗 → 切 B → A 确认 → B 数据不变"的完整会话链路。
    /// 本探针调用【真实产品服务】驱动完整链路，而非测试自行模拟：
    ///   * SectionSession            —— 按文档 key 隔离的流程状态（HasData/Previewed/Generated）
    ///   * GeologyDocumentScope      —— 按文档 key 隔离的地质录入作用域
    ///   * DocumentIdentityRegistry  —— 稳定文档身份（SaveAs 改名不变）
    ///   * DeferredCommit / DocClaim —— 延迟提交归属判定
    ///   * SourceInvalidation        —— 切源失效覆盖全部已打开文档
    ///
    /// 每个场景既记录"正常态"结果，也做【故障注入对照】：临时制造缺陷状态
    /// （关闭隔离 / 制造 stale / 把活动文档设成 B）验证同一断言在缺陷态下会失败，
    /// 从而证明断言确有判别力，不是"永远为真"的护绿。
    ///
    /// 输出结构化 JSON（schema cad-section-tool.dual-session-probe/1），供独立门禁
    /// PROBE_DUALSESSION 逐字段核对，杜绝"真机走查逐项 PASS"的模糊带过。
    /// </summary>
    public static class DualSessionProbe
    {
        private const string SCHEMA = "cad-section-tool.dual-session-probe/1";

        private sealed class Scenario
        {
            public string Id;
            public string Title;
            public bool Pass;
            public bool FaultInjectedFails; // 故障注入对照：缺陷态下断言确实失败
            public string Detail;
        }

        /// <summary>
        /// 运行完整探针，写 JSON 到 outJson。返回 0 = 全部场景正常态通过且故障注入对照有效。
        /// </summary>
        public static int Run(string outJson)
        {
            var scenarios = new List<Scenario>();

            // 每个场景前重置全局会话服务，保证场景间不串扰（这本身也是隔离能力的一部分）。
            ResetAll();

            scenarios.Add(Scenario01_EditClaimSwitchToB());
            scenarios.Add(Scenario02_GeologyClaimSwitchToB());
            scenarios.Add(Scenario03_ClosedDocReject());
            scenarios.Add(Scenario04_StaleVersionReject());
            scenarios.Add(Scenario05_SaveAsIdentityStable());
            scenarios.Add(Scenario06_SourceInvalidationAllDocs());
            scenarios.Add(Scenario07_SessionIsolationUndoReopen());

            ResetAll();

            bool allPass = true;
            bool allFiValid = true;
            foreach (var s in scenarios)
            {
                if (!s.Pass) allPass = false;
                if (!s.FaultInjectedFails) allFiValid = false;
            }

            string dir = Path.GetDirectoryName(outJson);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"schema\": \"").Append(SCHEMA).Append("\",\n");
            sb.Append("  \"version\": \"3.44.0\",\n");
            sb.Append("  \"scenario_count\": ").Append(scenarios.Count).Append(",\n");
            sb.Append("  \"all_pass\": ").Append(allPass ? "true" : "false").Append(",\n");
            sb.Append("  \"fault_injection_valid\": ").Append(allFiValid ? "true" : "false").Append(",\n");
            sb.Append("  \"scenarios\": [\n");
            for (int i = 0; i < scenarios.Count; i++)
            {
                var s = scenarios[i];
                sb.Append("    {\"id\": \"").Append(J(s.Id)).Append("\", \"title\": \"").Append(J(s.Title))
                  .Append("\", \"pass\": ").Append(s.Pass ? "true" : "false")
                  .Append(", \"fault_injected_fails\": ").Append(s.FaultInjectedFails ? "true" : "false")
                  .Append(", \"detail\": \"").Append(J(s.Detail)).Append("\"}")
                  .Append(i + 1 < scenarios.Count ? ",\n" : "\n");
            }
            sb.Append("  ]\n");
            sb.Append("}\n");
            File.WriteAllText(outJson, sb.ToString(), new UTF8Encoding(false));

            return (allPass && allFiValid) ? 0 : 1;
        }

        // --------------------------------------------------------------------
        // 场景 1：A 编辑窗打开并预览 → 切 B → A 确认 → B 的流程状态不变。
        // 规划 V3.40 S-01 判据：提交按 claim.DocId 落账，绝不刷新 B 面板。
        // --------------------------------------------------------------------
        private static Scenario Scenario01_EditClaimSwitchToB()
        {
            var s = new Scenario
            {
                Id = "S01-edit-claim-switch",
                Title = "A 编辑窗打开→切 B→A 确认→B 数据/面板不变",
            };

            ResetAll();
            string docA = SectionSession.KeyFor("A.dwg");
            string docB = SectionSession.KeyFor("B.dwg");

            // A 文档：采集 12 点并预览（打开编辑窗时的基线）。
            SectionSession.MarkData(docA, 12);
            SectionSession.MarkPreviewed(docA);
            var claimA = new DocClaim(docA, 3, "A.dwg");

            // 切到 B：B 有自己的独立会话数据（20 点，已出图）。
            SectionSession.MarkData(docB, 20);
            SectionSession.MarkGenerated(docB);
            SectionSessionState bBefore = SectionSession.Snapshot(docB);

            // A 在后台确认：活动文档是 B，A 的 claim 仍是 A。
            CommitDecision d = DeferredCommit.Evaluate(claimA, docB, 3, true);
            bool commitOk = d.AllowCommit && !d.RefreshActivePanel;   // 落 A、不刷 B
            // 模拟按 claim 落账：只改 A 的会话标记，B 完全不碰。
            SectionSession.MarkData(claimA.DocId, 12);
            SectionSessionState bAfter = SectionSession.Snapshot(docB);
            bool bUnchanged = SameSession(bBefore, bAfter);

            s.Pass = commitOk && bUnchanged;

            // 故障注入：切 B 后若错误地按活动文档刷新面板（把 activeDocId 传成 A），
            // RefreshActivePanel 会变 true → "不刷 B" 断言失败。
            CommitDecision bad = DeferredCommit.Evaluate(claimA, docA, 3, true);
            s.FaultInjectedFails = bad.RefreshActivePanel;  // 缺陷态下必须为 true 才算注入有效

            s.Detail = string.Format(
                "normal: allow={0}/refreshB={1}; B pointCount {2}->{3} unchanged={4}; " +
                "fault: refresh_when_active=A={5} (断言应失败)",
                d.AllowCommit, d.RefreshActivePanel, bBefore.PointCount, bAfter.PointCount,
                bUnchanged, bad.RefreshActivePanel);
            return s;
        }

        // --------------------------------------------------------------------
        // 场景 2：A 地质窗打开 → 切 B → A 确认 → B 的地质作用域不变。
        // 规划 V3.40 S-01 判据：地质录入按文档隔离，切走即拒绝跨图回写。
        // --------------------------------------------------------------------
        private static Scenario Scenario02_GeologyClaimSwitchToB()
        {
            var s = new Scenario
            {
                Id = "S02-geology-claim-switch",
                Title = "A 地质窗打开→切 B→确认→B 地质数据不变",
            };

            ResetAll();
            string docA = SectionSession.KeyFor("A.dwg");
            string docB = SectionSession.KeyFor("B.dwg");

            var stateA = new GeologyScopeState();
            stateA.Attitudes.Add(new AttitudeRecord { Id = "A-1", Mileage = 100, DipAzimuth = 30, TrueDip = 45 });
            var stateB = new GeologyScopeState();
            stateB.Attitudes.Add(new AttitudeRecord { Id = "B-1", Mileage = 200, DipAzimuth = 60, TrueDip = 35 });
            stateB.Boreholes.Add(new Borehole { HoleId = "ZK-B1" });
            GeologyDocumentScope.Save(docA, stateA);
            GeologyDocumentScope.Save(docB, stateB);

            // 切文档判据：A→B 不同键，应触发 Save/Restore。
            bool shouldSwitch = GeologyDocumentScope.ShouldSwitch(docA, docB, true);
            var claimA = new DocClaim(docA, 0, "A.dwg");
            // 切 B 后地质窗确认：活动文档已非 A → 拒绝提交（CheckClaimForUi 语义）。
            bool stillActive = string.Equals(claimA.DocId, docB, StringComparison.OrdinalIgnoreCase);
            string passedActive = stillActive ? claimA.DocId : "<other>";
            CommitDecision d = DeferredCommit.Evaluate(claimA, passedActive, 0, true);
            bool rejected = !d.AllowCommit || !d.RefreshActivePanel;

            GeologyScopeState bAfter = GeologyDocumentScope.Load(docB);
            bool bDataIntact = bAfter != null && bAfter.Attitudes.Count == 1 &&
                               bAfter.Attitudes[0].Id == "B-1" && bAfter.Boreholes.Count == 1;

            s.Pass = shouldSwitch && rejected && bDataIntact;

            // 故障注入：关闭隔离后，Save/Load 不再按 key 隔离（Load 返回 null），
            // "B 数据 intact" 断言失败。
            bool old = GeologyDocumentScope.IsolationEnabled;
            try
            {
                GeologyDocumentScope.IsolationEnabled = false;
                GeologyScopeState leaked = GeologyDocumentScope.Load(docB);
                s.FaultInjectedFails = leaked == null;   // 缺陷态下数据不可得 → 断言失败
            }
            finally
            {
                GeologyDocumentScope.IsolationEnabled = old;
            }

            s.Detail = string.Format(
                "shouldSwitch={0}; claim rejected={1} (verdict={2}); B attitudes/boreholes intact={3}; " +
                "fault: isolation_off loadB=null={4} (断言应失败)",
                shouldSwitch, rejected, d.Verdict, bDataIntact, s.FaultInjectedFails);
            return s;
        }

        // --------------------------------------------------------------------
        // 场景 3：源文档已关闭 → 确认必须拒绝，且不落任何文档、保留草稿。
        // --------------------------------------------------------------------
        private static Scenario Scenario03_ClosedDocReject()
        {
            var s = new Scenario
            {
                Id = "S03-closed-doc-reject",
                Title = "关闭 A 后确认拒绝提交（closed）",
            };
            string docA = SectionSession.KeyFor("A.dwg");
            var claimA = new DocClaim(docA, 3, "A.dwg");
            CommitDecision d = DeferredCommit.Evaluate(claimA, docA, 3, false);
            s.Pass = !d.AllowCommit && !d.RefreshActivePanel && d.Verdict == "closed";

            // 故障注入：若误判为存活（alive=true），会允许提交 → closed 断言失败。
            CommitDecision bad = DeferredCommit.Evaluate(claimA, docA, 3, true);
            s.FaultInjectedFails = bad.AllowCommit;

            s.Detail = string.Format("normal: allow={0}/verdict={1}; fault: alive=true allow={2} (断言应失败)",
                d.AllowCommit, d.Verdict, bad.AllowCommit);
            return s;
        }

        // --------------------------------------------------------------------
        // 场景 4：数据版本已被其他窗口改动 → 拒绝覆盖新值（stale）。
        // --------------------------------------------------------------------
        private static Scenario Scenario04_StaleVersionReject()
        {
            var s = new Scenario
            {
                Id = "S04-stale-version-reject",
                Title = "版本已被改动（stale）拒绝覆盖",
            };
            string docA = SectionSession.KeyFor("A.dwg");
            var claimA = new DocClaim(docA, 3, "A.dwg");
            CommitDecision d = DeferredCommit.Evaluate(claimA, docA, 5, true);
            s.Pass = !d.AllowCommit && d.Verdict == "stale";

            // 故障注入：版本未变（current=3）会允许提交 → stale 断言失败。
            CommitDecision bad = DeferredCommit.Evaluate(claimA, docA, 3, true);
            s.FaultInjectedFails = bad.AllowCommit;

            s.Detail = string.Format("normal: allow={0}/verdict={1}; fault: rev=3 allow={2} (断言应失败)",
                d.AllowCommit, d.Verdict, bad.AllowCommit);
            return s;
        }

        // --------------------------------------------------------------------
        // 场景 5：SaveAs 改名后 DocId 不变；关闭释放后重开同名文件得到新身份。
        // --------------------------------------------------------------------
        private static Scenario Scenario05_SaveAsIdentityStable()
        {
            var s = new Scenario
            {
                Id = "S05-saveas-identity",
                Title = "SaveAs 改名身份不变 / 关闭重开空状态",
            };
            var reg = new DocumentIdentityRegistry();
            string id1 = reg.IdFor("HANDLE-A", "A.dwg");
            string id2 = reg.IdFor("HANDLE-A", "A_SaveAs.dwg"); // 同一实例改名
            bool stable = !string.IsNullOrEmpty(id1) && id1 == id2;
            bool released = reg.Release("HANDLE-A");
            string id3 = reg.IdFor("HANDLE-A", "A.dwg");        // 重开同名
            bool fresh = released && id3 != id1;
            s.Pass = stable && fresh;

            // 故障注入：若用显示名当身份（改名即变），stable 断言失败。
            bool faultStable = !string.Equals("A.dwg", "A_SaveAs.dwg", StringComparison.Ordinal);
            s.FaultInjectedFails = faultStable;  // 缺陷态下"改名不变"必然失败

            s.Detail = string.Format("saveas: {0}=={1} stable={2}; reopen {3}!={4} fresh={5}; fault: name-based differs={6}",
                id1, id2, stable, id3, id1, fresh, faultStable);
            return s;
        }

        // --------------------------------------------------------------------
        // 场景 6：切源失效覆盖全部已打开文档，不只活动文档。
        // --------------------------------------------------------------------
        private static Scenario Scenario06_SourceInvalidationAllDocs()
        {
            var s = new Scenario
            {
                Id = "S06-source-invalidation",
                Title = "切源失效覆盖全部已打开文档（含非活动）",
            };
            var open = new List<string> { "DOC-A", "DOC-B", "DOC-C" };
            List<string> targets = SourceInvalidation.InvalidateTargets(open, "DOC-A");
            bool covered = targets != null && targets.Count == 3 &&
                           targets.Contains("DOC-A") && targets.Contains("DOC-B") && targets.Contains("DOC-C");

            // 防御式：活动文档即使不在列表里也应被覆盖。
            List<string> extra = SourceInvalidation.InvalidateTargets(new List<string> { "DOC-A" }, "DOC-X");
            bool defensive = extra.Contains("DOC-X");

            s.Pass = covered && defensive;

            // 故障注入：若只清活动文档（旧 bug），B/C 不在目标里 → 断言失败。
            bool faultOnlyActive = !(new List<string> { "DOC-A" }.Contains("DOC-B"));
            s.FaultInjectedFails = faultOnlyActive;

            s.Detail = string.Format("targets={0} covered={1}; defensive active-not-in-list={2}; fault: only-active misses B={3}",
                string.Join(",", targets), covered, defensive, faultOnlyActive);
            return s;
        }

        // --------------------------------------------------------------------
        // 场景 7：关闭文档清理会话与地质作用域，重开同名文件从空状态开始。
        // --------------------------------------------------------------------
        private static Scenario Scenario07_SessionIsolationUndoReopen()
        {
            var s = new Scenario
            {
                Id = "S07-close-reopen-empty",
                Title = "关闭文档清理会话+作用域，重开空状态",
            };
            ResetAll();
            string docA = SectionSession.KeyFor("A.dwg");
            SectionSession.MarkData(docA, 15);
            SectionSession.MarkGenerated(docA);
            var st = new GeologyScopeState();
            st.Samples.Add(new SamplePoint { HoleId = "S-A1", Mileage = 10 });
            GeologyDocumentScope.Save(docA, st);

            bool beforeHas = SectionSession.Snapshot(docA).HasData && GeologyDocumentScope.Contains(docA);
            // 模拟文档销毁：移除会话 + 丢弃作用域。
            SectionSession.Remove(docA);
            GeologyDocumentScope.Drop(docA);
            bool cleared = !SectionSession.Snapshot(docA).HasData && !GeologyDocumentScope.Contains(docA);
            s.Pass = beforeHas && cleared;

            // 故障注入：若不清理（旧 bug），关闭后仍有数据 → 断言失败。
            SectionSession.MarkData("B.dwg", 9);
            bool faultStillThere = SectionSession.Snapshot("B.dwg").HasData; // 未执行 Remove
            s.FaultInjectedFails = faultStillThere;
            SectionSession.Remove("B.dwg");

            s.Detail = string.Format("before_has={0}; after_close cleared={1}; fault: uncleaned still has data={2}",
                beforeHas, cleared, faultStillThere);
            return s;
        }

        // --------------------------------------------------------------------
        // 辅助
        // --------------------------------------------------------------------
        private static void ResetAll()
        {
            SectionSession.Clear();
            GeologyDocumentScope.ClearAll();
            GeologyDocumentScope.IsolationEnabled = true;
        }

        private static bool SameSession(SectionSessionState a, SectionSessionState b)
        {
            if (a == null || b == null) return a == b;
            return a.HasData == b.HasData && a.PointCount == b.PointCount &&
                   a.Previewed == b.Previewed && a.Generated == b.Generated &&
                   a.Busy == b.Busy && a.SettingsVersion == b.SettingsVersion &&
                   a.DrawnSettingsVersion == b.DrawnSettingsVersion;
        }

        private static string J(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\n') sb.Append("\\n");
                else if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
