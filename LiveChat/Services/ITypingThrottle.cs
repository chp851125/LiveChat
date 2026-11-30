namespace LiveChat.Services
{
    /// <summary>限制「正在輸入」事件的頻率。</summary>
    public interface ITypingThrottle
    {
        /// <summary>距離此人上一次放行已滿間隔時回傳 true 並記錄本次。</summary>
        bool TryAcquire(Guid userId);
    }
}
