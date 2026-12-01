using UnityEngine;
using QuietPlease;

public class VSObjectSwitcher : MonoBehaviour
{
    [Tooltip("Active only while VS1 is running")]
    [SerializeField] private GameObject[] onlyInVS1;
    [Tooltip("Active only while VS2 is running")]
    [SerializeField] private GameObject[] onlyInVS2;

    private void Start()
    {
        var gm = GameManager.Instance;
        if (gm == null) return;
        gm.VSChanged += Apply;
        if (gm.Current != null) Apply(gm.Current); // GameManager may already have started VS1
    }

    private void OnDestroy()
    {
        if (GameManager.Instance != null) GameManager.Instance.VSChanged -= Apply;
    }

    private void Apply(VSProfile profile)
    {
        bool vs1 = profile.type == VSType.VS1_ADHD;
        Set(onlyInVS1, vs1);
        Set(onlyInVS2, !vs1);
    }

    private static void Set(GameObject[] list, bool active)
    {
        foreach (var go in list)
            if (go != null) go.SetActive(active);
    }
}