using UnityEngine;

[DefaultExecutionOrder(1050)] // after JuiceCamera (1000), so the background follows this frame's shaken camera
public class ParallaxLayer2D : MonoBehaviour {
    [Header("Depth Tuning")]
    [Tooltip("0 = world-locked (foreground speed), 0.5 = mid-ground depth, 1 = camera-locked (infinitely far away).")]
    [SerializeField] Vector2 parallaxFactor = new Vector2(0.5f, 0.5f);

    [Header("Infinite Wrapping (Optional)")] 
    [SerializeField] bool infiniteHorizontal = false;
    [SerializeField] bool infiniteVertical = false;

    Transform cameraTransform; 
    
    Vector3 lastCameraPosition;
    float textureUnitSizeX;
    float textureUnitSizeY;

    void Start() {
        TryFindCamera();

        if (TryGetComponent<SpriteRenderer>(out var spriteRenderer) && spriteRenderer.sprite) {
            Sprite sprite = spriteRenderer.sprite;
            Texture2D texture = sprite.texture;
            textureUnitSizeX = (texture.width / sprite.pixelsPerUnit) * transform.localScale.x;
            textureUnitSizeY = (texture.height / sprite.pixelsPerUnit) * transform.localScale.y;
        }
    }

    bool TryFindCamera() {
        Camera cam = Camera.main;
        if (cam == null)
            return false;

        cameraTransform = cam.transform;
        lastCameraPosition = cameraTransform.position;
        return true;
    }

    void LateUpdate() {
        if (!cameraTransform && !TryFindCamera())
            return;

        Vector3 deltaMovement = cameraTransform.position - lastCameraPosition;
        transform.position += new Vector3(
            deltaMovement.x * parallaxFactor.x,
            deltaMovement.y * parallaxFactor.y,
            0f
        );
        lastCameraPosition = cameraTransform.position;

        if (infiniteHorizontal && textureUnitSizeX > 0f) {
            float diffX = cameraTransform.position.x - transform.position.x;
            if (Mathf.Abs(diffX) >= textureUnitSizeX) {
                float offsetX = diffX % textureUnitSizeX;
                transform.position = new Vector3(cameraTransform.position.x + offsetX, transform.position.y, transform.position.z);
            }
        }

        if (infiniteVertical && textureUnitSizeY > 0f) {
            float diffY = cameraTransform.position.y - transform.position.y;
            if (Mathf.Abs(diffY) >= textureUnitSizeY) {
                float offsetY = diffY % textureUnitSizeY;
                transform.position = new Vector3(transform.position.x, cameraTransform.position.y + offsetY, transform.position.z);
            }
        }
    }
}
