using imaGinaryPT.Models;

namespace imaGinaryPT.Services
{
    /// <summary>
    /// Profile 管理服务接口，负责 CRUD、持久化和活跃 Profile 切换
    /// </summary>
    public interface IProfileService
    {
        // ── 事件 ───────────────────────────────────────────────────────────────

        /// <summary>
        /// 当活跃 Profile 发生变化时触发（切换、删除当前、更新当前）
        /// </summary>
        event EventHandler<ApiProfile?>? ActiveProfileChanged;

        /// <summary>
        /// 当 Profile 列表发生任何变化（新增、删除、更新）时触发
        /// </summary>
        event EventHandler? ProfilesChanged;

        // ── 查询 ───────────────────────────────────────────────────────────────

        /// <summary>
        /// 获取当前活跃的 Profile（未选择时返回 null）
        /// </summary>
        ApiProfile? ActiveProfile { get; }

        /// <summary>
        /// 获取所有已保存的 Profile（返回副本列表，防止外部篡改）
        /// </summary>
        IReadOnlyList<ApiProfile> GetAllProfiles();

        /// <summary>
        /// 根据 ID 获取 Profile
        /// </summary>
        ApiProfile? GetProfileById(string id);

        // ── 操作 ───────────────────────────────────────────────────────────────

        /// <summary>
        /// 添加新 Profile。如果是第一个 Profile，自动设为活跃。
        /// </summary>
        /// <returns>添加后的 Profile（ID 已生成）</returns>
        Task<ApiProfile> AddProfileAsync(ApiProfile profile);

        /// <summary>
        /// 更新已有 Profile 的信息
        /// </summary>
        /// <returns>更新是否成功（false = ID 不存在）</returns>
        Task<bool> UpdateProfileAsync(ApiProfile profile);

        /// <summary>
        /// 删除 Profile。如果删除的是活跃 Profile，自动回退到列表中第一个。
        /// </summary>
        /// <returns>删除是否成功（false = ID 不存在）</returns>
        Task<bool> DeleteProfileAsync(string id);

        /// <summary>
        /// 切换活跃 Profile
        /// </summary>
        /// <returns>切换是否成功（false = ID 不存在）</returns>
        Task<bool> SetActiveProfileAsync(string id);

        // ── 生命周期 ──────────────────────────────────────────────────────────

        /// <summary>
        /// 从磁盘加载所有 Profile 数据（应用启动时调用）
        /// </summary>
        Task LoadAsync();
    }
}
