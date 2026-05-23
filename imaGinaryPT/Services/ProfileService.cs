using System.Text.Json;
using imaGinaryPT.Models;

namespace imaGinaryPT.Services
{
    /// <summary>
    /// Profile 管理服务实现，使用 JSON 文件持久化到 AppDataDirectory
    /// </summary>
    public class ProfileService : IProfileService
    {
        // ── 常量 ──────────────────────────────────────────────────────────────

        private const string ProfileFileName = "profiles.json";

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
        };

        // ── 内部状态 ──────────────────────────────────────────────────────────

        private ProfileStore _store = new();
        private readonly SemaphoreSlim _lock = new(1, 1);
        private readonly IImageGenerationService _imageService;
        private string? _filePath;

        // ── 事件 ──────────────────────────────────────────────────────────────

        public event EventHandler<ApiProfile?>? ActiveProfileChanged;
        public event EventHandler? ProfilesChanged;

        // ── 构造函数 ──────────────────────────────────────────────────────────

        public ProfileService(IImageGenerationService imageService)
        {
            _imageService = imageService;
        }

        // ── 查询 ──────────────────────────────────────────────────────────────

        public ApiProfile? ActiveProfile
        {
            get
            {
                if (_store.ActiveProfileId is null) return null;
                return _store.Profiles.FirstOrDefault(
                    p => p.Id == _store.ActiveProfileId);
            }
        }

        public IReadOnlyList<ApiProfile> GetAllProfiles()
            => _store.Profiles.AsReadOnly();

        public ApiProfile? GetProfileById(string id)
            => _store.Profiles.FirstOrDefault(p => p.Id == id);

        // ── 操作 ──────────────────────────────────────────────────────────────

        public async Task<ApiProfile> AddProfileAsync(ApiProfile profile)
        {
            await _lock.WaitAsync().ConfigureAwait(false);
            try
            {
                // 确保 ID 唯一
                if (string.IsNullOrWhiteSpace(profile.Id) ||
                    _store.Profiles.Any(p => p.Id == profile.Id))
                {
                    profile.Id = Guid.NewGuid().ToString("N");
                }

                profile.CreatedAt = DateTime.Now;
                profile.UpdatedAt = DateTime.Now;
                _store.Profiles.Add(profile);

                // 第一个 Profile 自动激活
                bool shouldActivate = _store.Profiles.Count == 1 ||
                                      _store.ActiveProfileId is null;
                if (shouldActivate)
                {
                    _store.ActiveProfileId = profile.Id;
                }

                await SaveAsync().ConfigureAwait(false);

                ProfilesChanged?.Invoke(this, EventArgs.Empty);
                if (shouldActivate)
                {
                    ApplyActiveProfile();
                    ActiveProfileChanged?.Invoke(this, ActiveProfile);
                }

                return profile;
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<bool> UpdateProfileAsync(ApiProfile profile)
        {
            await _lock.WaitAsync().ConfigureAwait(false);
            try
            {
                var existing = _store.Profiles.FirstOrDefault(p => p.Id == profile.Id);
                if (existing is null) return false;

                // 更新字段
                existing.Name = profile.Name;
                existing.ApiBaseUrl = profile.ApiBaseUrl;
                existing.ApiKey = profile.ApiKey;
                existing.Model = profile.Model;
                existing.ApiFormat = profile.ApiFormat;
                existing.ResponseFormat = profile.ResponseFormat;
                existing.TimeoutSeconds = profile.TimeoutSeconds;
                existing.Notes = profile.Notes;
                existing.UpdatedAt = DateTime.Now;

                await SaveAsync().ConfigureAwait(false);

                ProfilesChanged?.Invoke(this, EventArgs.Empty);

                // 如果更新的是当前活跃 Profile，同步刷新 ImageService 配置
                if (existing.Id == _store.ActiveProfileId)
                {
                    ApplyActiveProfile();
                    ActiveProfileChanged?.Invoke(this, ActiveProfile);
                }

                return true;
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<bool> DeleteProfileAsync(string id)
        {
            await _lock.WaitAsync().ConfigureAwait(false);
            try
            {
                var profile = _store.Profiles.FirstOrDefault(p => p.Id == id);
                if (profile is null) return false;

                bool wasActive = _store.ActiveProfileId == id;
                _store.Profiles.Remove(profile);

                // 如果删除的是活跃 Profile，回退到第一个
                if (wasActive)
                {
                    _store.ActiveProfileId = _store.Profiles.FirstOrDefault()?.Id;
                }

                await SaveAsync().ConfigureAwait(false);

                ProfilesChanged?.Invoke(this, EventArgs.Empty);
                if (wasActive)
                {
                    ApplyActiveProfile();
                    ActiveProfileChanged?.Invoke(this, ActiveProfile);
                }

                return true;
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task<bool> SetActiveProfileAsync(string id)
        {
            await _lock.WaitAsync().ConfigureAwait(false);
            try
            {
                var profile = _store.Profiles.FirstOrDefault(p => p.Id == id);
                if (profile is null) return false;

                if (_store.ActiveProfileId == id) return true; // 已经是活跃的

                _store.ActiveProfileId = id;
                await SaveAsync().ConfigureAwait(false);

                ApplyActiveProfile();
                ActiveProfileChanged?.Invoke(this, ActiveProfile);

                return true;
            }
            finally
            {
                _lock.Release();
            }
        }

        // ── 生命周期 ──────────────────────────────────────────────────────────

        public async Task LoadAsync()
        {
            await _lock.WaitAsync().ConfigureAwait(false);
            try
            {
                _filePath = Path.Combine(
                    FileSystem.AppDataDirectory, ProfileFileName);

                if (File.Exists(_filePath))
                {
                    try
                    {
                        var json = await File.ReadAllTextAsync(_filePath)
                            .ConfigureAwait(false);
                        var store = JsonSerializer.Deserialize<ProfileStore>(json, JsonOptions);
                        if (store is not null)
                        {
                            _store = store;
                        }
                    }
                    catch (JsonException)
                    {
                        // 文件损坏，使用空 store，旧文件会在下次保存时覆盖
                        _store = new ProfileStore();
                    }
                }

                // 验证 ActiveProfileId 仍然引用有效的 Profile
                if (_store.ActiveProfileId is not null &&
                    !_store.Profiles.Any(p => p.Id == _store.ActiveProfileId))
                {
                    _store.ActiveProfileId = _store.Profiles.FirstOrDefault()?.Id;
                }

                // 将活跃 Profile 应用到 ImageService
                ApplyActiveProfile();
            }
            finally
            {
                _lock.Release();
            }
        }

        // ── 私有方法 ──────────────────────────────────────────────────────────

        /// <summary>
        /// 将当前活跃 Profile 的配置同步到 ImageGenerationService
        /// </summary>
        private void ApplyActiveProfile()
        {
            var active = ActiveProfile;
            if (active is not null)
            {
                _imageService.UpdateConfiguration(active.ApiKey, active.ApiBaseUrl, active.TimeoutSeconds, active.ApiFormat);
            }
            else
            {
                _imageService.UpdateConfiguration(string.Empty, string.Empty);
            }
        }

        /// <summary>
        /// 将当前 store 序列化为 JSON 并写入磁盘
        /// </summary>
        private async Task SaveAsync()
        {
            if (_filePath is null)
            {
                _filePath = Path.Combine(
                    FileSystem.AppDataDirectory, ProfileFileName);
            }

            var json = JsonSerializer.Serialize(_store, JsonOptions);
            await File.WriteAllTextAsync(_filePath, json).ConfigureAwait(false);
        }
    }
}
