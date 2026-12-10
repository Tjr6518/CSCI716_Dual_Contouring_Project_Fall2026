using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

public class CharacterDrag : MonoBehaviour
{
    bool dragging = false;

    public bool showDistance = true;
    Plane height;
    Vector3 offset;

    private LineRenderer line;

    public TextMeshPro DistanceLabelPrefab;
    private TextMeshPro distance;
    public Vector3 textOffset = new Vector3(0, 1, 0);
    public Color color;
    Vector3 original;
    DCRTGenerator generator = null;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        height = new Plane(Vector3.up, transform.position);
        original = transform.position;

        
        distance = Instantiate(DistanceLabelPrefab, transform.position, Quaternion.identity);

        GameObject lineObject = new GameObject("DragLine");
        line = lineObject.AddComponent<LineRenderer>();
        line.positionCount = 2;
        line.useWorldSpace = true;
        line.enabled = false;
        line.material = new Material(Shader.Find("Sprites/Default"));
        line.startColor = color;
        line.endColor = color;

        distance.enabled = false;
        distance.color = color;
    }

    public void Set(DCRTGenerator gen, Color c, TextMeshPro textPrefab)
    {
        generator = gen;
        DistanceLabelPrefab = textPrefab;
        color = c;
    }

    // Update is called once per frame
    void Update()
    {
        if (!dragging && Input.GetMouseButtonDown(0))
        {
            Ray r = Camera.main.ScreenPointToRay(Input.mousePosition);
            if (Physics.Raycast(r, out RaycastHit hit))
            {
                if (hit.collider.gameObject == gameObject)
                {
                    original = transform.position;
                    dragging = true;
                    height = new Plane(Vector3.up, transform.position);
                    if (height.Raycast(r, out float dist))
                    {
                        offset = transform.position - r.GetPoint(dist);
                    }

                    if (showDistance)
                    {
                        line.enabled = true;
                        distance.enabled = true;
                    }
                    
                }
            }

        }
        else if (dragging && Input.GetMouseButton(0))
        {
            Ray r = Camera.main.ScreenPointToRay(Input.mousePosition);
            if (height.Raycast(r, out float dist))
            {
                Vector3 target = r.GetPoint(dist) + offset;
                target.y = transform.position.y;
                transform.position = target;
                if (generator is not null)
                {
                    float h = generator.GetHeight(transform.position);
                    float offset = transform.position.y - GetComponent<MeshRenderer>().bounds.min.y;
                    if (h != -1)
                    {
                        transform.position = new Vector3(transform.position.x, h + offset, transform.position.z);
                    }
                }
                UpdateMeasurement();
            }
        }
        else if (dragging && Input.GetMouseButtonUp(0))
        {
            dragging = false;
            if (generator is not null)
            {
                float h = generator.GetHeight(transform.position);
                float offset = transform.position.y - GetComponent<MeshRenderer>().bounds.min.y;
                if (h != -1)
                {
                    transform.position = new Vector3(transform.position.x, h + offset, transform.position.z);
                }
            }

            line.enabled = false;
            distance.enabled = false;
            
        }

    }

    void LateUpdate()
    {
        distance.transform.LookAt(Camera.main.transform.position);
        distance.transform.Rotate(0, 180, 0);
    }

    private void UpdateMeasurement()
    {
        float dist = Vector3.Distance(original, transform.position) * 5;

        line.SetPosition(0, original);
        line.SetPosition(1, transform.position);

        distance.text = dist.ToString("F2") + " ft.";

        float h = GetComponent<BoxCollider>().bounds.max.y;

        distance.transform.position = new Vector3( transform.position.x + textOffset.x, h + textOffset.y, transform.position.z + textOffset.z );

        

    }
}
