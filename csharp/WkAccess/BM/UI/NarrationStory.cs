namespace WkAccess.BM.UI;

/// <summary>
/// 第38项与第37项字幕/剧情模块之间的单向只读端口。
/// 主副本没有同组以外的实现，因此这里只保存同签名委托；默认全部为“不可用”，
/// 不会猜测剧情、缓存或伪造通知。联合接线补丁在真实类型可用时适配这些查询并订阅事件。
/// 这是依赖注入边界，不是另一套剧情识别算法，也不增加轮询。
/// </summary>
internal static class NarrationStory
{
    internal delegate bool TryMovieDelegate(int sequence, out int movie);

    private static readonly object Gate = new();
    private static Func<int, int, bool>? _isStory;
    private static TryMovieDelegate? _tryMovie;
    private static Func<bool>? _mediaActive;
    private static Func<bool>? _hasTakeover;
    private static Func<bool>? _observing;
    private static Func<int>? _cameraSequence;
    private static Func<bool>? _cameraReleased;
    private static Func<VISubfixItem, string, bool>? _matchesCaption;
    private static Func<VISubfixItem, string?>? _descriptionAnchor;

    internal static bool Bound
    {
        get { lock (Gate) return _isStory != null && _observing != null; }
    }

    internal static void Bind(
        Func<int, int, bool> isStory,
        TryMovieDelegate tryMovie,
        Func<bool> mediaActive,
        Func<bool> hasTakeover,
        Func<bool> observing,
        Func<int> cameraSequence,
        Func<bool> cameraReleased,
        Func<VISubfixItem, string, bool> matchesCaption,
        Func<VISubfixItem, string?> descriptionAnchor)
    {
        lock (Gate)
        {
            _isStory = isStory ?? throw new ArgumentNullException(nameof(isStory));
            _tryMovie = tryMovie ?? throw new ArgumentNullException(nameof(tryMovie));
            _mediaActive = mediaActive ?? throw new ArgumentNullException(nameof(mediaActive));
            _hasTakeover = hasTakeover ?? throw new ArgumentNullException(nameof(hasTakeover));
            _observing = observing ?? throw new ArgumentNullException(nameof(observing));
            _cameraSequence = cameraSequence ?? throw new ArgumentNullException(nameof(cameraSequence));
            _cameraReleased = cameraReleased ?? throw new ArgumentNullException(nameof(cameraReleased));
            _matchesCaption = matchesCaption ?? throw new ArgumentNullException(nameof(matchesCaption));
            _descriptionAnchor = descriptionAnchor ?? throw new ArgumentNullException(nameof(descriptionAnchor));
        }
    }

    internal static void Unbind()
    {
        lock (Gate)
        {
            _isStory = null;
            _tryMovie = null;
            _mediaActive = null;
            _hasTakeover = null;
            _observing = null;
            _cameraSequence = null;
            _cameraReleased = null;
            _matchesCaption = null;
            _descriptionAnchor = null;
        }
    }

    internal static bool MatchesStoryCaption(VISubfixItem item, string expected)
    {
        try { return Take(ref _matchesCaption)?.Invoke(item, expected) == true; }
        catch { return false; }
    }

    internal static string? DescriptionAnchor(VISubfixItem item)
    {
        try { return Take(ref _descriptionAnchor)?.Invoke(item); }
        catch { return null; }
    }

    internal static bool Observing
    {
        get { try { return Take(ref _observing)?.Invoke() == true; } catch { return false; } }
    }

    internal static bool IsStory(int sequence, int movie)
    {
        try
        {
            var f = Take(ref _isStory);
            return f != null && f(sequence, movie);
        }
        catch { return false; }
    }

    internal static bool TryMovie(int sequence, out int movie)
    {
        var f = Take(ref _tryMovie);
        if (f != null) return f(sequence, out movie);
        movie = -1;
        return false;
    }

    internal static bool MediaActive
    {
        get { try { return Take(ref _mediaActive)?.Invoke() == true; } catch { return false; } }
    }

    internal static bool HasTakeover
    {
        get { try { return Take(ref _hasTakeover)?.Invoke() == true; } catch { return false; } }
    }

    internal static int CameraSequence
    {
        get { try { var f = Take(ref _cameraSequence); return f == null ? 0 : f(); } catch { return 0; } }
    }

    internal static bool CameraReleased
    {
        get
        {
            try
            {
                var f = Take(ref _cameraReleased);
                // 没有相机事实来源时采用保守值：不能证明镜头还属于本段，就不启动口述。
                return f == null || f();
            }
            catch { return true; }
        }
    }

    private static T? Take<T>(ref T? slot) where T : class
    {
        lock (Gate) return slot;
    }
}
