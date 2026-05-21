using imaGinaryPT.Models;

namespace imaGinaryPT.Services
{
    public static class TaskActionBus
    {
        public static event Action<GenerationTask>? RegenerateRequested;
        public static event Action<GenerationTask>? ReuseConfigRequested;
        public static event Action<GenerationTask>? UseAsReferenceRequested;
        public static event Action<GenerationTask>? DeleteRequested;
        public static event Action<GenerationTask>? TagsChanged;

        public static void RequestRegenerate(GenerationTask task) => RegenerateRequested?.Invoke(task);
        public static void RequestReuseConfig(GenerationTask task) => ReuseConfigRequested?.Invoke(task);
        public static void RequestUseAsReference(GenerationTask task) => UseAsReferenceRequested?.Invoke(task);
        public static void RequestDelete(GenerationTask task) => DeleteRequested?.Invoke(task);
        public static void NotifyTagsChanged(GenerationTask task) => TagsChanged?.Invoke(task);
    }
}
