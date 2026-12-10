using UnityEngine;

public class CameraControls : MonoBehaviour
{

    [Header("Movement Settings")]
    public float normalSpeed = 10f;
    public float fastSpeed = 30f;
    public float lookSensitivity = 3f;

    private float rotationX = 0f;
    private float rotationY = 0f;


    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        Vector3 euler = transform.localRotation.eulerAngles;
        rotationX = euler.y;
        rotationY = -euler.x;
    }

    void Update()
    {
        // Camera Rotation (hold right-click to look around)
        if (Input.GetMouseButton(1))
        {
            rotationX += Input.GetAxis("Mouse X") * lookSensitivity;
            rotationY += Input.GetAxis("Mouse Y") * lookSensitivity;
            rotationY = Mathf.Clamp(rotationY, -90f, 90f); // prevent flipping upside down

            transform.localRotation = Quaternion.Euler(-rotationY, rotationX, 0f);
        }

        // Camera Movement (W, A, S, D, Q, E)
        // Hold shift to move faster
        float currentSpeed = Input.GetKey(KeyCode.LeftShift) ? fastSpeed : normalSpeed;

        Vector3 moveDirection = Vector3.zero;

        // WASD movement
        if (Input.GetKey(KeyCode.W)) moveDirection += transform.forward;
        if (Input.GetKey(KeyCode.S)) moveDirection -= transform.forward;
        if (Input.GetKey(KeyCode.A)) moveDirection -= transform.right;
        if (Input.GetKey(KeyCode.D)) moveDirection += transform.right;

        // Horizontal movement (Q and E keys)
        if (Input.GetKey(KeyCode.E)) moveDirection += Vector3.up;
        if (Input.GetKey(KeyCode.Q)) moveDirection -= Vector3.up;

        transform.position += moveDirection.normalized * currentSpeed * Time.deltaTime;
    }
}
