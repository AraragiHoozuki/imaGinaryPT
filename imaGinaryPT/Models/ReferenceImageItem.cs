namespace imaGinaryPT.Models
{
    public class ReferenceImageItem
    {
        public string FilePath { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public bool IsPasted { get; set; }
        public ImageSource ImageSource => ImageSource.FromFile(FilePath);
    }
}
