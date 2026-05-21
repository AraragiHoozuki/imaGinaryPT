using System.Security.Cryptography;

namespace imaGinaryPT.Services
{
    public interface IBlobStorageService
    {
        /// <summary>
        /// 保存数据到 blob 存储，返回文件路径。相同内容只存一份。
        /// </summary>
        Task<string> SaveBlobAsync(byte[] data, string extension);

        /// <summary>
        /// 根据文件路径保存到 blob（读取文件内容后按哈希存储）
        /// </summary>
        Task<string> SaveBlobFromFileAsync(string sourceFilePath);

        /// <summary>
        /// 检查 blob 文件是否存在
        /// </summary>
        bool Exists(string blobPath);

        /// <summary>
        /// 删除 blob 文件（调用方需确认无其他引用）
        /// </summary>
        void DeleteBlob(string blobPath);

        /// <summary>
        /// 判断路径是否属于 blob 存储目录
        /// </summary>
        bool IsBlobPath(string path);
    }

    public class BlobStorageService : IBlobStorageService
    {
        private readonly string _blobDir;
        private readonly SemaphoreSlim _lock = new(1, 1);

        public BlobStorageService()
        {
            _blobDir = Path.Combine(FileSystem.AppDataDirectory, "blobs");
            Directory.CreateDirectory(_blobDir);
        }

        public async Task<string> SaveBlobAsync(byte[] data, string extension)
        {
            var hash = ComputeHash(data);
            var fileName = $"{hash}{NormalizeExtension(extension)}";
            var filePath = Path.Combine(_blobDir, fileName);

            if (File.Exists(filePath))
                return filePath;

            await _lock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!File.Exists(filePath))
                    await File.WriteAllBytesAsync(filePath, data).ConfigureAwait(false);
            }
            finally
            {
                _lock.Release();
            }

            return filePath;
        }

        public async Task<string> SaveBlobFromFileAsync(string sourceFilePath)
        {
            var data = await File.ReadAllBytesAsync(sourceFilePath).ConfigureAwait(false);
            var ext = Path.GetExtension(sourceFilePath);
            return await SaveBlobAsync(data, ext);
        }

        public bool Exists(string blobPath) => File.Exists(blobPath);

        public void DeleteBlob(string blobPath)
        {
            if (IsBlobPath(blobPath) && File.Exists(blobPath))
            {
                try { File.Delete(blobPath); } catch { }
            }
        }

        public bool IsBlobPath(string path)
            => !string.IsNullOrEmpty(path) && path.StartsWith(_blobDir, StringComparison.OrdinalIgnoreCase);

        private static string ComputeHash(byte[] data)
        {
            var hashBytes = SHA256.HashData(data);
            return Convert.ToHexStringLower(hashBytes)[..32];
        }

        private static string NormalizeExtension(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return ".bin";
            if (!ext.StartsWith('.')) ext = "." + ext;
            return ext.ToLowerInvariant();
        }
    }
}