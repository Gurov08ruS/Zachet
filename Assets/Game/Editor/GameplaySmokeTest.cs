using UnityEditor;
using UnityEditor.SceneManagement;

namespace Zachet.Menu.Editor
{
    public static class GameplaySmokeTest
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Gameplay.unity", OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
    }
}
