namespace Mythos.Unleashed.Runtime.SceneFlow
{
    /// <summary>
    /// Optional project-owned setup that must approve a portal request before
    /// SceneTransit is changed or a scene load begins.
    /// </summary>
    public interface IScenePortalRequestInitializer
    {
        bool TryBeginSceneRequest(string targetScene, string targetSpawnPointName);

        void CancelSceneRequest();
    }
}
