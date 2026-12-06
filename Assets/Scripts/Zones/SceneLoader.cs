using System.Collections;
using LowDefMustard.Zones;
using Frankie.Stats;

namespace Frankie.Zones
{
    public class SceneLoader : SceneLoaderBase<SceneType>
    {
        protected override bool IsNewGameSceneType(SceneType sceneType) => sceneType == SceneType.New;
        protected override bool IsGameOverSceneType(SceneType sceneType) => sceneType == SceneType.GameOver;
        protected override IEnumerator PrepareLoadedScene() => CharacterPrefabScenePreload.PreloadForLoadedScene(); // After the scene load + restore
    }
}
