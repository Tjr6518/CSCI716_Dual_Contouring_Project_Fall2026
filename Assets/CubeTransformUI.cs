using DualContouring;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;


public class CubeTransformUI : MonoBehaviour
{
    private class ObjectEntry
    {
        public GameObject target;
        public Toggle toggle;
        public Vector3 euler;
    }

    public TextMeshPro DistanceLabelPrefab;

    public bool showDistance = true;
    private readonly List<ObjectEntry> objects = new List<ObjectEntry>();
    private RectTransform objectListContent;
    private int cubeCounter;

    private Slider scaleX, scaleY, scaleZ;
    private Slider rotateX, rotateY, rotateZ;
    private Slider moveX, moveY, moveZ;
    private Dropdown shapeSelector;
    private Dropdown operationSelector;
    private Dropdown colorSelector;
    private Slider brushSize;
    private Text brushSizeLabel;
    private Button undoBrushButton;
    private Toggle wireframeToggle;
    private Button deleteCharacterButton;

    private DCRTGenerator generator;
    private Font uiFont;

    [Header("Character Prefabs")]
    public GameObject[] characterPrefabs;

    private Dropdown characterSelector;
    private void Start()
    {
        uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        generator = FindFirstObjectByType<DCRTGenerator>();
        if (generator == null)
        {
            CreateDefaultGenerator();
        }
        else if (generator.CanvasObject == null)
        {
            generator.ConfigureCanvas(CreateDefaultSource());
        }

        CreateCanvas();
        //SpawnCharacter();
    }

    private void Update()
    {
        if (Input.GetMouseButtonDown(0))
        {
            Ray r = Camera.main.ScreenPointToRay(Input.mousePosition);

            if (Physics.Raycast(r, out RaycastHit hit) && generator.IsGeneratedMeshCollider(hit.collider))
            {
                ApplyBrushAtPointer();
            }
        }
    }

    private void CreateDefaultGenerator()
    {
        GameObject generatorObject = new GameObject(
            "Dual Contouring Generator",
            typeof(DCRTGenerator));

        generator = generatorObject.GetComponent<DCRTGenerator>();
        generator.gridSize = new Vector3Int(32, 32, 32);
        generator.voxelScale = 1.24f;
        generator.ConfigureCanvas(CreateDefaultSource());
    }

    private GameObject CreateDefaultSource()
    {
        GameObject source = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        source.name = "Dual Contouring Source";
        source.transform.position = new Vector3(16f, 16f, 16f);
        source.transform.localScale = Vector3.one * 12f;
        return source;
    }

    private void CreateCanvas()
    {
        GameObject canvasObject = new GameObject("Dual Contouring UI");
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        canvasObject.AddComponent<GraphicRaycaster>();

        if (FindFirstObjectByType<EventSystem>() == null)
        {
            GameObject eventSystem = new GameObject("EventSystem");
            eventSystem.AddComponent<EventSystem>();
            eventSystem.AddComponent<StandaloneInputModule>();
        }

        GameObject panel = CreateUIObject("Panel", canvasObject.transform);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0, 1);
        panelRect.anchorMax = new Vector2(0, 1);
        panelRect.pivot = new Vector2(0, 1);
        panelRect.anchoredPosition = new Vector2(20, -20);
        panelRect.sizeDelta = new Vector2(380, 0);
        panel.GetComponent<Image>().color = new Color(0.10f, 0.12f, 0.16f, 0.96f);

        VerticalLayoutGroup layout = panel.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(16, 16, 16, 16);
        layout.spacing = 8;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = panel.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        CreateLabel("Dual Contouring Editor", panel.transform, 32);
        Transform contouring_transform = CreateCollapsibleSection("Terrain Editor", panel.transform);
        shapeSelector = CreateDropdown("Brush Select", contouring_transform, "Cube", "Sphere", "Cylinder", "Torus", "Capsule");
        brushSize = CreateSlider("Brush size", contouring_transform, 0.5f, 10f);
        brushSize.SetValueWithoutNotify(4f);
        brushSizeLabel = brushSize.transform.parent.GetChild(0).GetComponent<Text>();
        UpdateBrushSizeLabel(brushSize.value);
        brushSize.onValueChanged.AddListener(UpdateBrushSizeLabel);
        operationSelector = CreateDropdown("Operation", contouring_transform, "Union", "Difference");
        colorSelector = CreateDropdown("Color", contouring_transform, "White", "Black", "Gray", "Brown", "Green");
        colorSelector.onValueChanged.AddListener(delegate
        {
            colorChanged();
        });

        CreateButton("Reset Mesh", contouring_transform, ResetMesh);
        undoBrushButton = CreateButton("Undo Brush", contouring_transform, UndoBrush);
        undoBrushButton.interactable = false;

        Transform visualization_transform = CreateCollapsibleSection("Visualization", panel.transform);

        CreateCheckbox("Show Wireframe", visualization_transform, generator.visualizeWireframe, isOn => generator.visualizeWireframe = isOn);
        CreateCheckbox("Show Quad Diagonals", visualization_transform, generator.showQuadDiagonals, isOn => generator.showQuadDiagonals = isOn);
        CreateCheckbox("Show Vertices", visualization_transform, generator.visualizeDualVertices, isOn => generator.visualizeDualVertices = isOn);

        Transform character_transform = CreateCollapsibleSection("Character", panel.transform);

        characterSelector = CreateDropdown("Choose Character", character_transform, GetCharacterNames());
        CreateButton("Create Character", character_transform, SpawnCharacter);
        deleteCharacterButton = CreateButton(
            "Delete Selected Character",
            character_transform,
            DeleteSelectedCharacter);
        deleteCharacterButton.interactable = false;

        Transform transform_transform = CreateCollapsibleSection("Transform", character_transform);

        Transform scaleSection = CreateCollapsibleSection("SCALE", transform_transform);
        scaleX = CreateSlider("Scale X", scaleSection, 0.1f, 3f);
        scaleY = CreateSlider("Scale Y", scaleSection, 0.1f, 3f);
        scaleZ = CreateSlider("Scale Z", scaleSection, 0.1f, 3f);
        scaleX.onValueChanged.AddListener(value => ApplyScale(0, value));
        scaleY.onValueChanged.AddListener(value => ApplyScale(1, value));
        scaleZ.onValueChanged.AddListener(value => ApplyScale(2, value));

        Transform rotationSection = CreateCollapsibleSection("ROTATION", transform_transform);
        rotateX = CreateSlider("Rotate X", rotationSection, 0f, 360f);
        rotateY = CreateSlider("Rotate Y", rotationSection, 0f, 360f);
        rotateZ = CreateSlider("Rotate Z", rotationSection, 0f, 360f);
        rotateX.onValueChanged.AddListener(value => ApplyRotation(0, value));
        rotateY.onValueChanged.AddListener(value => ApplyRotation(1, value));
        rotateZ.onValueChanged.AddListener(value => ApplyRotation(2, value));

        Transform positionSection = CreateCollapsibleSection("POSITION", transform_transform);
        moveX = CreateSlider("Move X", positionSection, -32f, 32f);
        moveY = CreateSlider("Move Y", positionSection, -32f, 32f);
        moveZ = CreateSlider("Move Z", positionSection, -32f, 32f);
        moveX.onValueChanged.AddListener(value => ApplyPosition(0, value));
        moveY.onValueChanged.AddListener(value => ApplyPosition(1, value));
        moveZ.onValueChanged.AddListener(value => ApplyPosition(2, value));

        CreateLabel("CHARACTERS", character_transform, 22);
        CreateObjectList(character_transform);
    }

    private void colorChanged()
    {
        Color color = Color.white;
        switch (colorSelector.value)
        {
            case 1:
                color = Color.black; break;
            case 2:
                color = Color.darkSlateGray; break;
            case 3:
                color = Color.saddleBrown; break;
            case 4:
                color = Color.forestGreen; break;
        }
        generator.SetMeshColor(color);
    }

    private void ApplyBrushAtPointer()
    {
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
        {
            return;
        }

        Camera camera = Camera.main;
        if (camera == null)
        {
            Debug.LogWarning("Cannot apply a shape because no MainCamera is available.");
            return;
        }

        Ray ray = camera.ScreenPointToRay(Input.mousePosition);
        RaycastHit[] hits = Physics.RaycastAll(ray);
        RaycastHit meshHit = default;
        bool foundMesh = false;
        float nearestDistance = float.PositiveInfinity;
        foreach (RaycastHit hit in hits)
        {
            if (generator.IsGeneratedMeshCollider(hit.collider) &&
                hit.distance < nearestDistance)
            {
                meshHit = hit;
                nearestDistance = hit.distance;
                foundMesh = true;
            }
        }

        if (!foundMesh)
        {
            return;
        }
        MeshShape shape;
        switch (shapeSelector.value)
        {
            case 0:
                shape = MeshShape.Cube; break;
            case 1:
                shape = MeshShape.Sphere; break;
            case 2:
                shape = MeshShape.Cylinder; break;
            case 3:
                shape = MeshShape.Torus; break;
            case 4:
                shape = MeshShape.Capsule; break;
            default:
                shape = MeshShape.CustomMesh; break;
        }
        CSGMode operation = operationSelector.value == 0
            ? CSGMode.Union
            : CSGMode.Difference;
        Vector3 inwardOffset = meshHit.normal * (brushSize.value * 0.025f);
        Quaternion rotation = shape == MeshShape.Cube
            ? Quaternion.FromToRotation(Vector3.up, meshHit.normal)
            : Quaternion.identity;
        if (!generator.ApplyShape(
                meshHit.point - inwardOffset,
                rotation,
                brushSize.value,
                shape,
                operation))
        {
            return;
        }

        undoBrushButton.interactable = true;
    }

    private void UpdateBrushSizeLabel(float value)
    {
        if (brushSizeLabel != null)
        {
            brushSizeLabel.text = "Brush size (" + value.ToString("0.0") + ")";
        }
    }

    private string[] GetCharacterNames()
    {
        if (characterPrefabs == null || characterPrefabs.Length == 0)
        {
            return new string[] { "No characters assigned" };
        }

        string[] names = new string[characterPrefabs.Length];

        for (int i = 0; i < characterPrefabs.Length; i++)
        {
            names[i] = characterPrefabs[i] != null ? characterPrefabs[i].name : "Missing Character";
        }

        return names;
    }

    /// Creates a cube near the source mesh
    public void SpawnCharacter()
    {
        if (characterPrefabs == null || characterPrefabs.Length == 0)
        {
            Debug.LogWarning("No character prefabs assigned!");
            return;
        }

        cubeCounter++;
        int index = cubeCounter - 1;

        int selectedIndex = characterSelector.value;

        if (selectedIndex < 0 || selectedIndex >= characterPrefabs.Length)
        {
            characterSelector.value = 0;
            selectedIndex = 0;
        }

        GameObject prefab = characterPrefabs[selectedIndex];

        if (prefab == null)
        {
            Debug.LogWarning("Selected character prefab is missing!");
            return;
        }

        //GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);

        Vector3 sourcePosition = generator.CanvasObject.transform.position;
        GameObject character = Instantiate(
        prefab,
        new Vector3(
            sourcePosition.x + ((index % 5) - 2) * 1.5f,
            sourcePosition.y,
            sourcePosition.z + ((index / 5) % 4) * 1.5f),
        Quaternion.identity);

        Animator animator = character.GetComponentInChildren<Animator>(true);

        character.name = $"{ prefab.name } { cubeCounter }";
        Color color = Color.HSVToRGB((index * 0.17f) % 1f, 0.6f, 1f);
        AddSelectableObject(character, color);
        CharacterDrag drag = character.AddComponent<CharacterDrag>();
        drag.Set(generator, color, DistanceLabelPrefab);
        float h = generator.GetHeight(drag.transform.position);
        float offset = drag.transform.position.y - drag.GetComponent<MeshRenderer>().bounds.min.y;
        if (h != -1)
        {
            drag.transform.position = new Vector3(drag.transform.position.x, h + offset, drag.transform.position.z);
        }
    }

  
    private void AddSelectableObject(GameObject target, Color color)
    {
        ObjectEntry entry = new ObjectEntry
        {
            target = target,
            euler = target.transform.eulerAngles,
            toggle = CreateObjectToggle(target.name, color)
        };
        objects.Add(entry);
        SelectOnly(entry);
    }

    private void SelectOnly(ObjectEntry chosen)
    {
        foreach (ObjectEntry entry in objects)
        {
            entry.toggle.SetIsOnWithoutNotify(entry == chosen);
        }

        SyncSlidersToSelection();
    }

    private void SyncSlidersToSelection()
    {
        ObjectEntry selected = null;
        foreach (ObjectEntry entry in objects)
        {
            if (entry.toggle.isOn)
            {
                selected = entry;
                break;
            }
        }

        bool hasSelection = selected != null;
        deleteCharacterButton.interactable = hasSelection;
        scaleX.interactable = hasSelection;
        scaleY.interactable = hasSelection;
        scaleZ.interactable = hasSelection;
        rotateX.interactable = hasSelection;
        rotateY.interactable = hasSelection;
        rotateZ.interactable = hasSelection;
        moveX.interactable = hasSelection;
        moveY.interactable = hasSelection;
        moveZ.interactable = hasSelection;

        if (selected == null)
        {
            return;
        }

        Transform target = selected.target.transform;
        scaleX.SetValueWithoutNotify(target.localScale.x);
        scaleY.SetValueWithoutNotify(target.localScale.y);
        scaleZ.SetValueWithoutNotify(target.localScale.z);
        rotateX.SetValueWithoutNotify(selected.euler.x);
        rotateY.SetValueWithoutNotify(selected.euler.y);
        rotateZ.SetValueWithoutNotify(selected.euler.z);
        moveX.SetValueWithoutNotify(target.position.x);
        moveY.SetValueWithoutNotify(target.position.y);
        moveZ.SetValueWithoutNotify(target.position.z);
    }

    private void DeleteSelectedCharacter()
    {
        ObjectEntry selected = null;
        foreach (ObjectEntry entry in objects)
        {
            if (entry.toggle.isOn)
            {
                selected = entry;
                break;
            }
        }

        if (selected == null)
        {
            Debug.LogWarning("Select a character before deleting.");
            return;
        }

        objects.Remove(selected);
        Destroy(selected.toggle.gameObject);
        Destroy(selected.target);
        if (objects.Count > 0)
        {
            SelectOnly(objects[objects.Count - 1]);
        }
        else
        {
            SyncSlidersToSelection();
        }
    }

    private void ResetMesh()
    {
        generator.ResetMesh();
    }

    private void UndoBrush()
    {
        if (!generator.UndoLastBrush())
        {
            undoBrushButton.interactable = false;
        }
    }

    private void ApplyScale(int axis, float value)
    {
        foreach (ObjectEntry entry in objects)
        {
            if (!entry.toggle.isOn)
            {
                continue;
            }

            Vector3 scale = entry.target.transform.localScale;
            scale[axis] = value;
            entry.target.transform.localScale = scale;
        }
    }

    private void ApplyRotation(int axis, float value)
    {
        foreach (ObjectEntry entry in objects)
        {
            if (!entry.toggle.isOn)
            {
                continue;
            }

            entry.euler[axis] = value;
            entry.target.transform.rotation = Quaternion.Euler(entry.euler);
        }
    }

    private void ApplyPosition(int axis, float value)
    {
        foreach (ObjectEntry entry in objects)
        {
            if (!entry.toggle.isOn)
            {
                continue;
            }

            Vector3 position = entry.target.transform.position;
            position[axis] = value;
            entry.target.transform.position = position;
        }
    }

    private GameObject CreateUIObject(string objectName, Transform parent)
    {
        GameObject obj = new GameObject(objectName, typeof(RectTransform), typeof(Image));
        obj.transform.SetParent(parent, false);
        return obj;
    }

    private void CreateLabel(string text, Transform parent, int fontSize)
    {
        GameObject obj = new GameObject(text, typeof(RectTransform), typeof(Text));
        obj.transform.SetParent(parent, false);

        Text label = obj.GetComponent<Text>();
        label.text = text;
        label.font = uiFont;
        label.fontSize = fontSize;
        label.color = Color.white;
        label.alignment = TextAnchor.MiddleLeft;
        obj.AddComponent<LayoutElement>().preferredHeight = fontSize + 12;
    }

    private Slider CreateSlider(string labelText, Transform parent, float min, float max)
    {
        GameObject row = new GameObject(
            labelText + " Row",
            typeof(RectTransform),
            typeof(HorizontalLayoutGroup),
            typeof(LayoutElement));
        row.transform.SetParent(parent, false);

        HorizontalLayoutGroup rowLayout = row.GetComponent<HorizontalLayoutGroup>();
        rowLayout.spacing = 8;
        rowLayout.childAlignment = TextAnchor.MiddleCenter;
        rowLayout.childControlWidth = true;
        rowLayout.childControlHeight = true;
        rowLayout.childForceExpandWidth = false;
        rowLayout.childForceExpandHeight = false;
        row.GetComponent<LayoutElement>().preferredHeight = 32;

        GameObject labelObject = new GameObject(
            "Label",
            typeof(RectTransform),
            typeof(Text),
            typeof(LayoutElement));
        labelObject.transform.SetParent(row.transform, false);

        Text label = labelObject.GetComponent<Text>();
        label.text = labelText;
        label.font = uiFont;
        label.fontSize = 17;
        label.color = Color.white;
        label.alignment = TextAnchor.MiddleLeft;
        labelObject.GetComponent<LayoutElement>().preferredWidth = 100;

        GameObject sliderObject = DefaultControls.CreateSlider(new DefaultControls.Resources());
        sliderObject.name = labelText + " Slider";
        sliderObject.transform.SetParent(row.transform, false);
        LayoutElement sliderLayout = sliderObject.AddComponent<LayoutElement>();
        sliderLayout.flexibleWidth = 1;
        sliderLayout.preferredHeight = 20;

        sliderObject.transform.Find("Background").GetComponent<Image>().color =
            new Color(0.25f, 0.28f, 0.34f);
        sliderObject.transform.Find("Fill Area/Fill").GetComponent<Image>().color =
            new Color(0.15f, 0.7f, 1f);
        sliderObject.transform.Find("Handle Slide Area/Handle").GetComponent<Image>().color =
            Color.white;

        Slider slider = sliderObject.GetComponent<Slider>();
        slider.minValue = min;
        slider.maxValue = max;
        slider.wholeNumbers = false;
        slider.SetValueWithoutNotify(0f);
        return slider;
    }

    private Dropdown CreateDropdown(string labelText, Transform parent, params string[] options)
    {
        GameObject row = new GameObject(
            labelText + " Row",
            typeof(RectTransform),
            typeof(HorizontalLayoutGroup),
            typeof(LayoutElement));
        row.transform.SetParent(parent, false);

        HorizontalLayoutGroup rowLayout = row.GetComponent<HorizontalLayoutGroup>();
        rowLayout.spacing = 8;
        rowLayout.childAlignment = TextAnchor.MiddleCenter;
        rowLayout.childControlWidth = true;
        rowLayout.childControlHeight = true;
        rowLayout.childForceExpandWidth = false;
        rowLayout.childForceExpandHeight = false;
        row.GetComponent<LayoutElement>().preferredHeight = 36;

        GameObject labelObject = new GameObject(
            "Label",
            typeof(RectTransform),
            typeof(Text),
            typeof(LayoutElement));
        labelObject.transform.SetParent(row.transform, false);

        Text label = labelObject.GetComponent<Text>();
        label.text = labelText;
        label.font = uiFont;
        label.fontSize = 17;
        label.color = Color.white;
        label.alignment = TextAnchor.MiddleLeft;
        labelObject.GetComponent<LayoutElement>().preferredWidth = 100;

        GameObject dropdownObject = DefaultControls.CreateDropdown(new DefaultControls.Resources());
        dropdownObject.name = labelText + " Dropdown";
        dropdownObject.transform.SetParent(row.transform, false);
        LayoutElement dropdownLayout = dropdownObject.AddComponent<LayoutElement>();
        dropdownLayout.flexibleWidth = 1;
        dropdownLayout.preferredHeight = 30;

        Dropdown dropdown = dropdownObject.GetComponent<Dropdown>();
        dropdown.ClearOptions();
        dropdown.AddOptions(new List<string>(options));
        dropdown.captionText.font = uiFont;
        dropdown.captionText.color = Color.black;
        dropdown.itemText.font = uiFont;
        dropdown.itemText.color = Color.black;
        dropdownObject.GetComponent<Image>().color =
            new Color(0.88f, 0.89f, 0.91f);
        dropdown.SetValueWithoutNotify(0);
        return dropdown;
    }

    private Transform CreateCollapsibleSection(string title, Transform parent)
    {
        GameObject headerObject = new GameObject(
            title + " Header",
            typeof(RectTransform),
            typeof(Image),
            typeof(Button),
            typeof(LayoutElement));
        headerObject.transform.SetParent(parent, false);
        headerObject.GetComponent<Image>().color = new Color(0.16f, 0.19f, 0.25f);
        headerObject.GetComponent<LayoutElement>().preferredHeight = 34;

        GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(Text));
        textObject.transform.SetParent(headerObject.transform, false);
        Stretch(textObject.GetComponent<RectTransform>());

        Text headerText = textObject.GetComponent<Text>();
        headerText.text = "- " + title;
        headerText.font = uiFont;
        headerText.fontSize = 19;
        headerText.color = Color.white;
        headerText.alignment = TextAnchor.MiddleLeft;
        headerText.rectTransform.offsetMin = new Vector2(10, 0);

        GameObject contentObject = new GameObject(
            title + " Controls",
            typeof(RectTransform),
            typeof(VerticalLayoutGroup),
            typeof(ContentSizeFitter));
        contentObject.transform.SetParent(parent, false);

        VerticalLayoutGroup contentLayout = contentObject.GetComponent<VerticalLayoutGroup>();
        contentLayout.spacing = 6;
        contentLayout.childControlWidth = true;
        contentLayout.childControlHeight = true;
        contentLayout.childForceExpandWidth = true;
        contentLayout.childForceExpandHeight = false;
        contentObject.GetComponent<ContentSizeFitter>().verticalFit =
            ContentSizeFitter.FitMode.PreferredSize;

        bool expanded = true;
        headerObject.GetComponent<Button>().onClick.AddListener(() =>
        {
            expanded = !expanded;
            contentObject.SetActive(expanded);
            headerText.text = (expanded ? "- " : "+ ") + title;
        });

        return contentObject.transform;
    }

    private void CreateObjectList(Transform parent)
    {
        GameObject scrollObject = new GameObject(
            "Object List",
            typeof(RectTransform),
            typeof(Image),
            typeof(ScrollRect),
            typeof(LayoutElement));
        scrollObject.transform.SetParent(parent, false);
        scrollObject.GetComponent<Image>().color = new Color(0.06f, 0.07f, 0.10f, 1f);
        scrollObject.GetComponent<LayoutElement>().preferredHeight = 200;

        GameObject viewport = new GameObject(
            "Viewport",
            typeof(RectTransform),
            typeof(RectMask2D));
        viewport.transform.SetParent(scrollObject.transform, false);
        Stretch(viewport.GetComponent<RectTransform>());

        GameObject content = new GameObject(
            "Content",
            typeof(RectTransform),
            typeof(VerticalLayoutGroup),
            typeof(ContentSizeFitter));
        content.transform.SetParent(viewport.transform, false);

        objectListContent = content.GetComponent<RectTransform>();
        objectListContent.anchorMin = new Vector2(0, 1);
        objectListContent.anchorMax = new Vector2(1, 1);
        objectListContent.pivot = new Vector2(0.5f, 1);
        objectListContent.anchoredPosition = Vector2.zero;
        objectListContent.sizeDelta = Vector2.zero;

        VerticalLayoutGroup listLayout = content.GetComponent<VerticalLayoutGroup>();
        listLayout.padding = new RectOffset(8, 8, 6, 6);
        listLayout.spacing = 4;
        listLayout.childControlWidth = true;
        listLayout.childControlHeight = true;
        listLayout.childForceExpandWidth = true;
        listLayout.childForceExpandHeight = false;
        content.GetComponent<ContentSizeFitter>().verticalFit =
            ContentSizeFitter.FitMode.PreferredSize;

        ScrollRect scroll = scrollObject.GetComponent<ScrollRect>();
        scroll.viewport = viewport.GetComponent<RectTransform>();
        scroll.content = objectListContent;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 25f;
    }

    private Toggle CreateObjectToggle(string objectName, Color color)
    {
        GameObject toggleObject = DefaultControls.CreateToggle(new DefaultControls.Resources());
        toggleObject.name = objectName + " Toggle";
        toggleObject.transform.SetParent(objectListContent, false);
        toggleObject.AddComponent<LayoutElement>().preferredHeight = 28;

        toggleObject.transform.Find("Background").GetComponent<Image>().color =
            new Color(0.25f, 0.28f, 0.34f);
        Transform checkmark = toggleObject.transform.Find("Background/Checkmark");
        checkmark.GetComponent<Image>().color = new Color(0.15f, 0.7f, 1f);
        checkmark.GetComponent<RectTransform>().sizeDelta = new Vector2(12, 12);

        Text label = toggleObject.transform.Find("Label").GetComponent<Text>();
        label.text = objectName;
        label.font = uiFont;
        label.fontSize = 17;
        label.color = color;
        label.alignment = TextAnchor.MiddleLeft;

        Toggle toggle = toggleObject.GetComponent<Toggle>();
        toggle.SetIsOnWithoutNotify(false);
        toggle.onValueChanged.AddListener(_ => SyncSlidersToSelection());
        return toggle;
    }

    private Toggle CreateCheckbox(string labelText, Transform parent, bool initialValue, UnityEngine.Events.UnityAction<bool> onChanged)
    {
        GameObject toggleObject = DefaultControls.CreateToggle(new DefaultControls.Resources());
        toggleObject.name = labelText + " Toggle";
        toggleObject.transform.SetParent(parent, false);
        toggleObject.AddComponent<LayoutElement>().preferredHeight = 28;

        toggleObject.transform.Find("Background").GetComponent<Image>().color = new Color(0.25f, 0.28f, 0.34f);

        Transform checkmark = toggleObject.transform.Find("Background/Checkmark");
        checkmark.GetComponent<Image>().color = new Color(0.15f, 0.7f, 1f);
        checkmark.GetComponent<RectTransform>().sizeDelta = new Vector2(12, 12);

        Text label = toggleObject.transform.Find("Label").GetComponent<Text>();
        label.text = labelText;
        label.font = uiFont;
        label.fontSize = 17;
        label.color = Color.white;
        label.alignment = TextAnchor.MiddleLeft;

        Toggle toggle = toggleObject.GetComponent<Toggle>();
        toggle.SetIsOnWithoutNotify(initialValue);
        toggle.onValueChanged.AddListener(onChanged);
        return toggle;
    }

    private Button CreateButton(
        string buttonText,
        Transform parent,
        UnityEngine.Events.UnityAction action)
    {
        GameObject buttonObject = new GameObject(
            buttonText,
            typeof(RectTransform),
            typeof(Image),
            typeof(Button),
            typeof(LayoutElement));
        buttonObject.transform.SetParent(parent, false);
        buttonObject.GetComponent<Image>().color = new Color(0.1f, 0.45f, 0.85f);
        buttonObject.GetComponent<LayoutElement>().preferredHeight = 42;
        Button button = buttonObject.GetComponent<Button>();
        button.onClick.AddListener(action);

        GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(Text));
        textObject.transform.SetParent(buttonObject.transform, false);
        Stretch(textObject.GetComponent<RectTransform>());

        Text text = textObject.GetComponent<Text>();
        text.text = buttonText;
        text.font = uiFont;
        text.fontSize = 19;
        text.color = Color.white;
        text.alignment = TextAnchor.MiddleCenter;
        return button;
    }

    private void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
