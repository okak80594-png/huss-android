using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ControlFreak2;

// HUSS Android touch bootstrap.
// Keeps the CF2-Rig layout from mobilecontrolswithoutPIRACY.unitypackage and adds
// USE (Mouse1), SHIELD and DASH as CF2 touch buttons next to the existing controls.
public class MobileBootstrap : MonoBehaviour
{
    static MobileBootstrap instance;
    static GameObject persistentEventSystem;

    GameObject rig;
    GameObject panelGo;
    GameControllerScript gc;
    bool addingButtons;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
        if (instance != null) return;
        Application.targetFrameRate = 60;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        UnityEngine.Input.multiTouchEnabled = true;
        UnityEngine.Input.simulateMouseWithTouches = true;

        var go = new GameObject("HUSS MobileBootstrap");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<MobileBootstrap>();

        persistentEventSystem = new GameObject("EventSystem (HUSS)");
        persistentEventSystem.AddComponent<EventSystem>();
        persistentEventSystem.AddComponent<StandaloneInputModule>();
        DontDestroyOnLoad(persistentEventSystem);
    }

    void Awake()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    void Start()
    {
        StartCoroutine(DeferredApply());
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        StartCoroutine(DeferredApply());
    }

    IEnumerator DeferredApply()
    {
        // Let the scene finish Awake/OnEnable.
        yield return null;
        yield return null;
        ApplyScene();
    }

    void CleanupExtraEventSystems()
    {
        var all = FindObjectsOfType<EventSystem>(true);
        for (int i = 0; i < all.Length; i++)
        {
            var es = all[i];
            if (es == null) continue;
            if (persistentEventSystem != null && es.gameObject == persistentEventSystem) continue;
            Destroy(es.gameObject);
        }
    }

    void ApplyScene()
    {
        CleanupExtraEventSystems();
        gc = FindObjectOfType<GameControllerScript>();
        bool gameplay = gc != null;
        if (gameplay)
        {
            EnsureRig();
            if (rig != null) rig.SetActive(Time.timeScale > 0f);
        }
        else
        {
            if (rig != null) rig.SetActive(false);
        }
    }

    void EnsureRig()
    {
        if (rig != null)
        {
            if (!rig.activeSelf) rig.SetActive(true);
            return;
        }
        var prefab = Resources.Load<GameObject>("CF2-Rig");
        if (prefab == null)
        {
            Debug.LogError("[HUSS-Mobile] Resources/CF2-Rig.prefab not found!");
            return;
        }
        rig = Instantiate(prefab, transform);
        rig.name = "CF2-Rig";

        Transform panelT = rig.transform.Find("CF2-Canvas/CF2-Panel");
        if (panelT != null)
        {
            panelGo = panelT.gameObject;
            panelGo.SetActive(true);
            var panel = panelGo.GetComponent<TouchControlPanel>();
            if (panel != null) panel.InvalidateHierarchy();
        }
        else
        {
            Debug.LogError("[HUSS-Mobile] CF2-Panel not found under CF2-Rig");
        }

        var itemImages = rig.GetComponentsInChildren<ItemImageScript>(true);
        for (int i = 0; i < itemImages.Length; i++)
        {
            if (itemImages[i] != null) itemImages[i].gs = gc;
        }

        if (!addingButtons)
        {
            addingButtons = true;
            AddExtraButtons();
        }
    }

    void AddExtraButtons()
    {
        if (panelGo == null) return;
        Transform interaction = panelGo.transform.Find("Interaction");
        if (interaction == null)
        {
            Debug.LogError("[HUSS-Mobile] Interaction button not found in CF2-Rig");
            return;
        }

        // New row directly above the existing Interaction/Run/Mirror row.
        // USE = Mouse1 (use item), SHIELD = F (shield toggle), DASH = Q (forward dash).
        CreateButton(interaction, "USE", "USE", new Vector2(-62.6f, 143f), new Vector2(75f, 75f), null, "Fire2");
        CreateButton(interaction, "SHIELD", "SHIELD", new Vector2(-162.3f, 143f), new Vector2(75f, 75f), KeyCode.F, null);
        CreateButton(interaction, "DASH", "DASH", new Vector2(-262f, 143f), new Vector2(75f, 75f), KeyCode.Q, null);

        var panel = panelGo.GetComponent<TouchControlPanel>();
        if (panel != null) panel.InvalidateHierarchy();
    }

    void CreateButton(Transform source, string goName, string labelText, Vector2 anchoredPos, Vector2 size, KeyCode? key, string axisName)
    {
        GameObject go = Instantiate(source.gameObject, panelGo.transform);
        go.name = goName;
        go.transform.SetAsLastSibling();
        var rt = go.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
        }

        // Remove the old Interaction icon; keep the round background.
        Transform oldIcon = go.transform.Find("Interaction-Sprite");
        if (oldIcon != null) Destroy(oldIcon.gameObject);

        var tb = go.GetComponent<TouchButton>();
        if (tb != null)
        {
            tb.toggle = false;
            tb.pressBinding.Clear();
            tb.pressBinding.Enable();
            if (axisName != null)
                tb.pressBinding.AddAxis().SetAxis(axisName, true);
            if (key.HasValue)
                tb.pressBinding.AddKey(key.Value);
        }

        // Text label
        var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
        labelGo.transform.SetParent(go.transform, false);
        var lrt = (RectTransform)labelGo.transform;
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = Vector2.zero;
        lrt.offsetMax = Vector2.zero;
        lrt.localScale = Vector3.one;
        var text = labelGo.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = labelText;
        text.fontSize = labelText.Length > 4 ? 13 : 16;
        text.fontStyle = FontStyle.Bold;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        var shadow = labelGo.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.9f);
        shadow.effectDistance = new Vector2(1.2f, -1.2f);
    }

    void Update()
    {
        bool show = gc != null && Time.timeScale > 0f;
        if (rig != null && rig.activeSelf != show)
            rig.SetActive(show);

        // CF2 turns this off when a rig becomes active; Unity UI (pause/menus/learning)
        // needs simulated mouse from the first touch to click Buttons.
        UnityEngine.Input.simulateMouseWithTouches = true;
    }
}
