using UnityEngine;

namespace Zachet.Menu
{
    [DisallowMultipleComponent]
    public sealed class DevelopmentOnlyUI : MonoBehaviour
    {
        void Awake()
        {
            gameObject.SetActive(Application.isEditor || Debug.isDebugBuild);
        }
    }
}
