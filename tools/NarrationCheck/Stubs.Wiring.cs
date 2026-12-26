// 仅当以 -p:WiringRoot=镜像根 构建镜像接线专项时，NarrationStoryWiring 才引用此同签名CgSpeaker相机端口。
internal static class CgSpeaker
{
    internal static int CameraSequence { get; set; }
    internal static bool CameraReleased { get; set; }
}
