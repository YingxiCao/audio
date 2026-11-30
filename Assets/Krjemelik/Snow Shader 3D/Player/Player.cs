using UnityEngine;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class Player : MonoBehaviour
{
    [Header("移动")]
    [SerializeField] private float _speed = 3f;

    [Header("视角")]
    [SerializeField] private Transform _viewCamera;
    [SerializeField] private float _mouseSensitivity = 2f;
    [SerializeField] private float _lookLimit = 85f;

    [Header("走路动画")]
    [SerializeField] private Animator _animator;

    private float _pitch;

    private void Start()
    {
        // 自动寻找角色的 Animator
        if (_animator == null)
        {
            _animator = GetComponentInChildren<Animator>();
        }

        if (_animator != null)
        {
            // 角色位移由本脚本控制，避免动画推动角色
            _animator.applyRootMotion = false;
        }

        SetWalking(false);

        // 自动寻找 Player 子物体中的摄像机
        if (_viewCamera == null)
        {
            Camera childCamera = GetComponentInChildren<Camera>();

            if (childCamera != null)
            {
                _viewCamera = childCamera.transform;
            }
        }

        if (_viewCamera == null)
        {
            Debug.LogError("请给 Player 指定 View Camera。", this);
            enabled = false;
            return;
        }

        _pitch = Mathf.DeltaAngle(
            0f,
            _viewCamera.localEulerAngles.x
        );

        LockCursor();
    }

    private void Update()
    {
        bool escapePressed;
        bool mouseClicked;

#if ENABLE_INPUT_SYSTEM
        escapePressed =
            Keyboard.current != null &&
            Keyboard.current.escapeKey.wasPressedThisFrame;

        mouseClicked =
            Mouse.current != null &&
            Mouse.current.leftButton.wasPressedThisFrame;
#else
        escapePressed = Input.GetKeyDown(KeyCode.Escape);
        mouseClicked = Input.GetMouseButtonDown(0);
#endif

        // 按 Esc：释放鼠标并停止走路动画
        if (escapePressed)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            SetWalking(false);
            return;
        }

        // 鼠标释放时，不移动、不播放走路动画
        if (Cursor.lockState != CursorLockMode.Locked)
        {
            SetWalking(false);

            // 点击游戏画面后，重新控制
            if (mouseClicked)
            {
                LockCursor();
            }

            return;
        }

        Look();
        Move();
    }

    private void Look()
    {
        Vector2 mouseInput = Vector2.zero;

#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null)
        {
            mouseInput = Mouse.current.delta.ReadValue() * 0.05f;
        }
#else
        mouseInput = new Vector2(
            Input.GetAxisRaw("Mouse X"),
            Input.GetAxisRaw("Mouse Y")
        );
#endif

        float yaw = mouseInput.x * _mouseSensitivity;
        float pitchChange = mouseInput.y * _mouseSensitivity;

        // 左右看：旋转 Player
        transform.Rotate(0f, yaw, 0f, Space.World);

        // 上下看：只旋转子摄像机
        _pitch -= pitchChange;
        _pitch = Mathf.Clamp(_pitch, -_lookLimit, _lookLimit);

        _viewCamera.localRotation = Quaternion.Euler(
            _pitch,
            0f,
            0f
        );
    }

    protected virtual void Move()
    {
        Vector2 input = ReadMovementInput();

        // 根据 Player 当前朝向计算水平移动方向
        Vector3 forward = Vector3.ProjectOnPlane(
            transform.forward,
            Vector3.up
        ).normalized;

        Vector3 right = Vector3.Cross(Vector3.up, forward);

        Vector3 direction =
            forward * input.y +
            right * input.x;

        // 防止斜向移动更快
        direction = Vector3.ClampMagnitude(direction, 1f);

        Vector3 movement = direction * _speed * Time.deltaTime;

        transform.position += movement;

        // 只有发生移动时才播放走路动画
        SetWalking(movement.sqrMagnitude > 0f);
    }

    private Vector2 ReadMovementInput()
    {
        Vector2 input = Vector2.zero;

#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;

        if (keyboard == null)
        {
            return input;
        }

        if (keyboard.wKey.isPressed) input.y += 1f;
        if (keyboard.sKey.isPressed) input.y -= 1f;
        if (keyboard.aKey.isPressed) input.x -= 1f;
        if (keyboard.dKey.isPressed) input.x += 1f;
#else
        if (Input.GetKey(KeyCode.W)) input.y += 1f;
        if (Input.GetKey(KeyCode.S)) input.y -= 1f;
        if (Input.GetKey(KeyCode.A)) input.x -= 1f;
        if (Input.GetKey(KeyCode.D)) input.x += 1f;
#endif

        return input;
    }

    private void SetWalking(bool isWalking)
    {
        if (_animator != null)
        {
            _animator.speed = isWalking ? 1f : 0f;
        }
    }

    private void LockCursor()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
        {
            SetWalking(false);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void OnDisable()
    {
        SetWalking(false);

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
}