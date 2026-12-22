using System;

namespace CadSectionTool.Utils
{
    #region 自定义异常基类

    /// <summary>
    /// 剖面工具自定义异常基类
    /// 所有业务异常都应继承自此基类
    /// 用于区分系统异常和业务异常
    /// </summary>
    public class SectionToolException : Exception
    {
        /// <summary>
        /// 错误代码
        /// </summary>
        public int ErrorCode { get; protected set; }

        /// <summary>
        /// 用户友好的错误提示（中文）
        /// </summary>
        public string UserMessage { get; protected set; }

        /// <summary>
        /// 是否为用户操作导致的错误（如取消选择）
        /// </summary>
        public bool IsUserCancelled { get; protected set; }

        public SectionToolException() : base() { }

        public SectionToolException(string message) : base(message)
        {
            UserMessage = message;
        }

        public SectionToolException(string message, Exception innerException)
            : base(message, innerException)
        {
            UserMessage = message;
        }

        public SectionToolException(int errorCode, string userMessage, string debugMessage)
            : base(debugMessage)
        {
            ErrorCode = errorCode;
            UserMessage = userMessage;
        }
    }

    #endregion

    #region 具体异常类型

    /// <summary>
    /// 用户取消操作异常
    /// 当用户按ESC或取消选择时抛出
    /// </summary>
    public class UserCancelledException : SectionToolException
    {
        public UserCancelledException()
            : base(1001, "用户取消了操作。", "User cancelled the operation.")
        {
            IsUserCancelled = true;
        }

        public UserCancelledException(string operation)
            : base(1001, $"用户取消了「{operation}」操作。", $"User cancelled: {operation}")
        {
            IsUserCancelled = true;
        }
    }

    /// <summary>
    /// 数据验证异常
    /// 当输入数据不符合要求时抛出
    /// </summary>
    public class DataValidationException : SectionToolException
    {
        public DataValidationException(string userMessage)
            : base(2001, userMessage, $"Data validation failed: {userMessage}")
        {
        }

        public DataValidationException(string userMessage, string fieldName)
            : base(2001, userMessage, $"Data validation failed for field: {fieldName}")
        {
        }
    }

    /// <summary>
    /// 剖面数据不足异常
    /// 当数据点不足无法生成剖面图时抛出
    /// </summary>
    public class InsufficientDataException : SectionToolException
    {
        public InsufficientDataException(int requiredCount, int actualCount)
            : base(2002,
                  $"剖面数据不足，至少需要 {requiredCount} 个点，当前只有 {actualCount} 个。",
                  $"Insufficient data: required={requiredCount}, actual={actualCount}")
        {
        }

        public InsufficientDataException(string message)
            : base(2002, message, message)
        {
        }
    }

    /// <summary>
    /// 等高线未找到异常
    /// 当未检测到任何等高线时抛出
    /// </summary>
    public class NoContourFoundException : SectionToolException
    {
        public NoContourFoundException()
            : base(2003,
                  "未检测到任何等高线。请确认等高线图层是否正确，或剖面线是否穿过等高线。",
                  "No contour lines found.")
        {
        }

        public NoContourFoundException(string reason)
            : base(2003,
                  $"未检测到等高线：{reason}",
                  $"No contour found: {reason}")
        {
        }
    }

    /// <summary>
    /// CAD数据库操作异常
    /// 当数据库读写失败时抛出
    /// </summary>
    public class DatabaseOperationException : SectionToolException
    {
        // R2/P1-16 · 旧构造用三参重载未传 innerException，ErrorHandler 的"内部异常"链为空，
        // 现场丢失真正的 AutoCAD 错误码/路径。改用带 inner 的基类构造并在体内赋自有属性。
        public DatabaseOperationException(string operation, Exception innerException)
            : base($"Database operation failed: {operation}", innerException)
        {
            ErrorCode = 3001;
            UserMessage = $"数据库操作失败（{operation}）。请尝试重开图纸后重试。";
        }
    }

    /// <summary>
    /// 配置文件异常
    /// 当配置读取或保存失败时抛出
    /// </summary>
    public class ConfigurationException : SectionToolException
    {
        public ConfigurationException(string message)
            : base(4001,
                  $"配置文件异常：{message}",
                  $"Configuration error: {message}")
        {
        }
    }

    /// <summary>
    /// 几何计算异常
    /// 当几何计算失败时抛出
    /// </summary>
    public class GeometryException : SectionToolException
    {
        public GeometryException(string message)
            : base(5001, message, $"Geometry error: {message}")
        {
        }

        public GeometryException(string message, Exception innerException)
            : base(5001,
                  "几何计算过程中出现异常。",
                  $"Geometry error: {message}")
        {
        }
    }

    #endregion

    #region 错误代码定义

    /// <summary>
    /// 错误代码常量定义
    /// </summary>
    public static class ErrorCodes
    {
        // 1xxx - 用户操作
        public const int UserCancelled = 1001;
        public const int UserInputInvalid = 1002;

        // 2xxx - 数据相关
        public const int DataValidationFailed = 2001;
        public const int InsufficientData = 2002;
        public const int NoContourFound = 2003;
        public const int ElevationNotFound = 2004;

        // 3xxx - CAD数据库
        public const int DatabaseError = 3001;
        public const int TransactionFailed = 3002;
        public const int EntityNotFound = 3003;

        // 4xxx - 配置相关
        public const int ConfigError = 4001;

        // 5xxx - 几何计算
        public const int GeometryError = 5001;
        public const int IntersectionFailed = 5002;

        // 9xxx - 系统级
        public const int UnknownError = 9999;
    }

    #endregion
}
