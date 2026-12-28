namespace CadSectionTool.Core
{
    /// <summary>
    /// V368 / U-S3 · 编辑类非模态子窗防重入闸门（CAD-free 纯逻辑）。
    /// 打开瞬间占用，关闭回调释放；重复点击入口不会二次打开或覆盖回调目标。
    /// </summary>
    public sealed class ChildFormReentryGuard
    {
        private bool _open;

        public bool IsOpen { get { return _open; } }

        public bool TryBegin()
        {
            if (_open) return false;
            _open = true;
            return true;
        }

        public void End()
        {
            _open = false;
        }
    }
}
