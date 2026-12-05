using UnityEngine;

public class PlayerControl : MonoBehaviour
{
    [Header("移动与跳跃")]
    [Tooltip("默认行走速度")]
    public float speed = 3f;
    [Tooltip("按住 LeftShift 时的奔跑速度")]
    public float runSpeed = 6f;
    [Tooltip("跳跃起跳速度")]
    public float jumpForce = 6f;
    [Tooltip("空中移动控制倍率")]
    [Range(0f, 1f)]
    public float airControlRate = 0.65f;
    [Tooltip("接地检测球体半径")]
    public float groundCheckRadius = 0.28f;
    [Tooltip("接地检测向下延伸距离")]
    public float groundCheckExtraDistance = 0.12f;
    [Tooltip("离地缓冲时间（Coyote Time），提升平台边缘跳跃容错")]
    public float coyoteTime = 0.1f;
    [Tooltip("跳跃按键预输入缓冲时间")]
    public float jumpBufferTime = 0.12f;

    [Header("视角与灵敏度")]
    [Tooltip("水平鼠标灵敏度")]
    public float xScensitivity = 10f;
    [Tooltip("垂直鼠标灵敏度")]
    public float yScensitivity = 10f;
    [Tooltip("开镜时的鼠标灵敏度倍率，防止放大后视角过飘")]
    [Range(0.1f, 1f)]
    public float aimSensitivityRate = 0.55f;
    [Tooltip("俯仰角上下限")]
    public float maxPitchAngle = 80f;

    [Header("开镜与枪位对齐")]
    [Tooltip("平时视野 FOV")]
    public float normalFOV = 60f;
    [Tooltip("开镜视野 FOV（推荐 42~50，过小容易产生贴脸畸变）")]
    public float aimFOV = 45f;
    [Tooltip("开镜时移速倍率")]
    public float aimSpeedRate = 0.5f;
    [Tooltip("开镜切换平滑速度")]
    public float aimLerpSpeed = 10f;
    [Tooltip("启动时自动把手动挂在 Effector Hand Right 下的 Gun 对齐到官方插槽 P_LPSP_Inventory")]
    public bool autoAlignGunToInventory = true;
    [Tooltip("武器根节点（留空则自动查找 Gun）")]
    public Transform weaponTransform;
    [Tooltip("腰射状态下的武器本地位置微调")]
    public Vector3 hipPositionOffset = Vector3.zero;
    [Tooltip("开镜状态下的武器本地位置微调（可在运行中实时微调对齐准星）")]
    public Vector3 aimPositionOffset = Vector3.zero;
    [Tooltip("开镜状态下的武器本地欧拉角微调")]
    public Vector3 aimRotationOffset = Vector3.zero;

    [Header("武器随动与后坐力")]
    [Tooltip("开启轻微的镜头晃动随动（开镜时自动大幅减弱）")]
    public bool enableWeaponSway = true;
    public float swayAmount = 0.012f;
    public float swayMaxAmount = 0.035f;
    public float swaySmooth = 10f;
    [Range(0f, 1f)]
    public float aimSwayMultiplier = 0.15f;
    [Tooltip("后坐力抬头跟手速度")]
    public float recoilSnappiness = 18f;
    [Tooltip("后坐力自动回正速度")]
    public float recoilReturnSpeed = 10f;
    [Tooltip("累计后坐力最大抬头角度")]
    public float maxRecoilPitch = 14f;

    [Header("音效设置（留空自动从 Resources 加载）")]
    public AudioClip footstepClip;
    public AudioClip jumpClip;
    public float walkStepInterval = 0.5f;
    public float runStepInterval = 0.34f;
    [Range(0f, 1f)]
    public float footstepVolume = 0.45f;
    [Range(0f, 1f)]
    public float jumpVolume = 0.6f;

    [Header("HUD 自动装配")]
    [Tooltip("场景中不存在 FpsHudController 时，运行时自动生成动态准星与弹药 UI")]
    public bool autoCreateHudIfMissing = true;

    // 对外只读状态，供 Weapon 与 HUD 读取
    public bool IsAiming => isAiming;
    public float AimValue => aimValue;
    public bool IsRunning => isRunning;
    public bool IsGrounded => isGrounded;
    public float MoveAmount => currentMoveAmount;
    public bool JustRelockedThisFrame => justRelockedThisFrame;
    public Camera PlayerCamera => cam;

    private bool isGrounded;
    private bool isAiming;
    private bool isRunning;
    private float aimValue;
    private float xRotation;
    private float yRotation;
    private float currentMoveAmount;
    private bool justRelockedThisFrame;

    // 物理输入缓存（在 Update 采集，在 FixedUpdate 执行）
    private Vector2 moveInput;
    private float coyoteTimer;
    private float jumpBufferTimer;
    private float stepTimer;

    // 后坐力状态
    private Vector2 targetRecoil;
    private Vector2 currentRecoil;
    private float appliedRecoilYaw;

    // 武器基础本地坐标（用于叠加开镜微调与随动）
    private Vector3 weaponBaseLocalPos;
    private Quaternion weaponBaseLocalRot = Quaternion.identity;
    private Vector3 currentSwayOffset;
    private bool hasWeaponBaseTransform;

    // 缓存组件，避免运行期重复查找
    private Rigidbody rb;
    private Animator ani;
    private Collider col;
    private Camera cam;
    private Weapon weapon;
    private AudioSource audioSource;

    // 预分配缓冲，消除接地检测的 GC 分配
    private readonly Collider[] groundOverlapBuffer = new Collider[12];

    // 缓存 Animator 参数哈希，避免每帧字符串哈希开销
    private static readonly int HashAim = Animator.StringToHash("Aim");
    private static readonly int HashAiming = Animator.StringToHash("Aiming");
    private static readonly int HashMovement = Animator.StringToHash("Movement");
    private static readonly int HashRunning = Animator.StringToHash("Running");

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        ani = GetComponentInChildren<Animator>();
        col = GetComponent<Collider>();
        if (col == null) col = GetComponentInChildren<Collider>();
        cam = GetComponentInChildren<Camera>();
        if (cam == null) cam = Camera.main;
        weapon = GetComponent<Weapon>();

        // 确保场景中至少有一个 AudioListener，避免音效无声且 Console 刷屏警告
        if (FindObjectOfType<AudioListener>() == null)
        {
            GameObject listenerHost = cam != null ? cam.gameObject : gameObject;
            listenerHost.AddComponent<AudioListener>();
        }

        // 防止玩家刚体在碰撞或旋转时倾倒，并开启插值保证高帧率下画面顺滑
        if (rb != null)
        {
            rb.constraints = RigidbodyConstraints.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
        }

        // 准备玩家音频源（脚步与跳跃）
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
        }
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;

        if (footstepClip == null)
        {
            footstepClip = Resources.Load<AudioClip>("player_footsteps");
        }
        if (jumpClip == null)
        {
            jumpClip = Resources.Load<AudioClip>("JumpExert_01_Female2");
        }
    }

    void Start()
    {
        AlignGunToInventoryIfNeeded();

        if (cam != null)
        {
            cam.fieldOfView = normalFOV;
        }

        // 锁定并隐藏鼠标
        LockCursor(true);

        // 若场景中还没有 HUD，则自动创建一份运行时 HUD
        if (autoCreateHudIfMissing && FindObjectOfType<FpsHudController>() == null)
        {
            FpsHudController.CreateRuntimeHud(this, weapon);
        }
    }

    void Update()
    {
        HandleCursorLock();
        ReadMovementInput();
        UpdateMouseAndRecoil();
        UpdateAimAndWeaponPose();
        UpdateFootstepsAndAnimator();
    }

    void FixedUpdate()
    {
        CheckGround();
        ApplyMovementAndJump();
    }

    /// <summary>
    /// 由 Weapon 在每次开火时调用，叠加视角后坐力
    /// </summary>
    public void ApplyRecoil(float pitchKick, float yawKick)
    {
        targetRecoil.x = Mathf.Clamp(targetRecoil.x + pitchKick, 0f, maxRecoilPitch);
        targetRecoil.y += yawKick;
    }

    /// <summary>
    /// 供外部或编辑器工具对齐武器到官方插槽 P_LPSP_Inventory
    /// </summary>
    public void AlignGunToInventoryIfNeeded()
    {
        if (weaponTransform == null)
        {
            weaponTransform = FindChildByName(transform, "Gun");
            if (weaponTransform == null)
            {
                weaponTransform = FindChildByName(transform, "P_LPSP_WEP_AR_01");
            }
        }

        if (weaponTransform == null) return;

        if (autoAlignGunToInventory)
        {
            Transform inventorySocket = FindChildByName(transform, "P_LPSP_Inventory");
            if (inventorySocket != null && weaponTransform.parent != inventorySocket)
            {
                // 确保插槽下原有未激活的同名模型不会与当前 Gun 冲突
                for (int i = 0; i < inventorySocket.childCount; i++)
                {
                    Transform child = inventorySocket.GetChild(i);
                    if (child != weaponTransform && child.name.Contains("P_LPSP_WEP_AR"))
                    {
                        child.gameObject.SetActive(false);
                    }
                }

                // 挂回官方动画插槽并归零本地变换，使开镜动画与摄像机严格对齐
                weaponTransform.SetParent(inventorySocket, false);
                weaponTransform.localPosition = Vector3.zero;
                weaponTransform.localRotation = Quaternion.identity;
                weaponTransform.localScale = Vector3.one;
            }
        }

        weaponBaseLocalPos = weaponTransform.localPosition;
        weaponBaseLocalRot = weaponTransform.localRotation;
        hasWeaponBaseTransform = true;
    }

    private void HandleCursorLock()
    {
        justRelockedThisFrame = false;

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            LockCursor(false);
        }
        else if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked)
        {
            LockCursor(true);
            // 本帧只用于重新锁定鼠标，通知武器不要误开一枪
            justRelockedThisFrame = true;
        }
    }

    private void LockCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    private void ReadMovementInput()
    {
        if (Cursor.lockState != CursorLockMode.Locked)
        {
            moveInput = Vector2.zero;
            currentMoveAmount = 0f;
            return;
        }

        moveInput.x = Input.GetAxisRaw("Horizontal");
        moveInput.y = Input.GetAxisRaw("Vertical");
        currentMoveAmount = Mathf.Clamp01(moveInput.magnitude);

        if (Input.GetKeyDown(KeyCode.Space))
        {
            jumpBufferTimer = jumpBufferTime;
        }
        else if (jumpBufferTimer > 0f)
        {
            jumpBufferTimer -= Time.deltaTime;
        }
    }

    private void UpdateMouseAndRecoil()
    {
        // 平滑衰减目标后坐力，并让当前后坐力跟手追踪目标值
        targetRecoil = Vector2.Lerp(targetRecoil, Vector2.zero, recoilReturnSpeed * Time.deltaTime);
        currentRecoil = Vector2.Lerp(currentRecoil, targetRecoil, recoilSnappiness * Time.deltaTime);

        float recoilYawDelta = currentRecoil.y - appliedRecoilYaw;
        appliedRecoilYaw = currentRecoil.y;

        float mouseX = 0f;
        float mouseY = 0f;

        if (Cursor.lockState == CursorLockMode.Locked)
        {
            float sensMultiplier = Mathf.Lerp(1f, aimSensitivityRate, aimValue);
            mouseX = Input.GetAxisRaw("Mouse X") * xScensitivity * sensMultiplier;
            mouseY = Input.GetAxisRaw("Mouse Y") * yScensitivity * sensMultiplier;

            xRotation -= mouseY;
            xRotation = Mathf.Clamp(xRotation, -maxPitchAngle, maxPitchAngle);
        }

        // 水平旋转累加到 yRotation（不再直接旋转带 Rigidbody 插值的根节点，彻底消除 50Hz 物理插值导致的视角拉扯卡顿）
        yRotation += mouseX + recoilYawDelta;

        // 上下俯仰（叠加垂直后坐力，限制在安全角度内）
        float finalPitch = Mathf.Clamp(xRotation - currentRecoil.x, -maxPitchAngle, maxPitchAngle);
        Quaternion headRot = Quaternion.Euler(0f, yRotation, 0f) * Quaternion.Euler(finalPitch, 0f, 0f);
        if (ani != null)
        {
            ani.transform.localRotation = headRot;
        }
        else if (cam != null)
        {
            cam.transform.localRotation = headRot;
        }

        // 计算轻微的武器鼠标随动偏移
        if (enableWeaponSway && Cursor.lockState == CursorLockMode.Locked)
        {
            float swayScale = Mathf.Lerp(1f, aimSwayMultiplier, aimValue);
            float sx = Mathf.Clamp(-Input.GetAxisRaw("Mouse X") * swayAmount * swayScale, -swayMaxAmount, swayMaxAmount);
            float sy = Mathf.Clamp(-Input.GetAxisRaw("Mouse Y") * swayAmount * swayScale, -swayMaxAmount, swayMaxAmount);
            Vector3 targetSway = new Vector3(sx, sy, 0f);
            currentSwayOffset = Vector3.Lerp(currentSwayOffset, targetSway, swaySmooth * Time.deltaTime);
        }
        else
        {
            currentSwayOffset = Vector3.Lerp(currentSwayOffset, Vector3.zero, swaySmooth * Time.deltaTime);
        }
    }

    private void UpdateAimAndWeaponPose()
    {
        bool reloading = weapon != null && weapon.IsReloading;
        isAiming = Input.GetMouseButton(1) && Cursor.lockState == CursorLockMode.Locked && !reloading;

        float targetAim = isAiming ? 1f : 0f;
        aimValue = Mathf.MoveTowards(aimValue, targetAim, aimLerpSpeed * Time.deltaTime);

        // 平滑过渡视野 FOV（使用 SmoothStep 让起止更柔和）
        float smoothAim = Mathf.SmoothStep(0f, 1f, aimValue);
        if (cam != null)
        {
            cam.fieldOfView = Mathf.Lerp(normalFOV, aimFOV, smoothAim);
        }

        // 同步给角色 Animator
        if (ani != null)
        {
            ani.SetBool(HashAim, isAiming);
            ani.SetFloat(HashAiming, smoothAim);
        }

        // 叠加腰射/开镜微调偏移与轻微随动，方便随时在 Inspector 里微调机瞄高度
        if (hasWeaponBaseTransform && weaponTransform != null)
        {
            Vector3 offsetPos = Vector3.Lerp(hipPositionOffset, aimPositionOffset, smoothAim);
            Quaternion offsetRot = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(aimRotationOffset), smoothAim);
            weaponTransform.localPosition = weaponBaseLocalPos + offsetPos + currentSwayOffset;
            weaponTransform.localRotation = weaponBaseLocalRot * offsetRot;
        }
    }

    private void CheckGround()
    {
        isGrounded = false;

        Vector3 checkOrigin;
        float radius = groundCheckRadius;

        if (col != null)
        {
            Bounds bounds = col.bounds;
            radius = Mathf.Min(groundCheckRadius, Mathf.Max(0.1f, Mathf.Min(bounds.extents.x, bounds.extents.z) * 0.9f));
            checkOrigin = new Vector3(bounds.center.x, bounds.min.y + radius * 0.5f - groundCheckExtraDistance, bounds.center.z);
        }
        else
        {
            checkOrigin = transform.position + Vector3.up * (radius * 0.5f - groundCheckExtraDistance);
        }

        // 使用 OverlapSphereNonAlloc 并跳过玩家自身碰撞体，不受 Layer 设置影响且无 GC
        int hitCount = Physics.OverlapSphereNonAlloc(checkOrigin, radius, groundOverlapBuffer, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hitCount; i++)
        {
            Collider c = groundOverlapBuffer[i];
            if (c != null && !c.transform.IsChildOf(transform))
            {
                isGrounded = true;
                break;
            }
        }

        if (isGrounded)
        {
            coyoteTimer = coyoteTime;
        }
        else if (coyoteTimer > 0f)
        {
            coyoteTimer -= Time.fixedDeltaTime;
        }
    }

    private void ApplyMovementAndJump()
    {
        if (rb == null) return;

        bool reloading = weapon != null && weapon.IsReloading;
        bool wantRun = Input.GetKey(KeyCode.LeftShift) && !isAiming && !reloading && moveInput.y > 0.1f;
        isRunning = wantRun && currentMoveAmount > 0.1f && isGrounded;

        float targetSpeed = wantRun ? runSpeed : speed;
        if (isAiming) targetSpeed *= aimSpeedRate;

        // 按视角当前的水平朝向计算前后左右移动方向
        Quaternion moveYawRot = transform.rotation * Quaternion.Euler(0f, yRotation, 0f);
        Vector3 moveForward = moveYawRot * Vector3.forward;
        Vector3 moveRight = moveYawRot * Vector3.right;
        Vector3 desiredDir = moveRight * moveInput.x + moveForward * moveInput.y;
        if (desiredDir.sqrMagnitude > 1f) desiredDir.Normalize();

        Vector3 targetHorizontalVel = desiredDir * targetSpeed;
        Vector3 currentVel = rb.velocity;

        if (isGrounded)
        {
            rb.velocity = new Vector3(targetHorizontalVel.x, currentVel.y, targetHorizontalVel.z);
        }
        else
        {
            // 空中保留一定惯性，同时允许微调落点
            Vector3 airVel = Vector3.Lerp(
                new Vector3(currentVel.x, 0f, currentVel.z),
                targetHorizontalVel,
                airControlRate * 8f * Time.fixedDeltaTime);
            rb.velocity = new Vector3(airVel.x, currentVel.y, airVel.z);
        }

        // 执行带缓冲的跳跃
        if (jumpBufferTimer > 0f && coyoteTimer > 0f)
        {
            jumpBufferTimer = 0f;
            coyoteTimer = 0f;
            isGrounded = false;

            // 先清零竖直速度再施加跳跃速度，避免斜坡或下坠时跳跃高度忽高忽低
            Vector3 v = rb.velocity;
            v.y = jumpForce;
            rb.velocity = v;

            PlayOneShotRandomPitch(jumpClip, jumpVolume, 0.94f, 1.06f);
        }
    }

    private void UpdateFootstepsAndAnimator()
    {
        if (ani != null)
        {
            ani.SetFloat(HashMovement, currentMoveAmount, 0.1f, Time.deltaTime);
            ani.SetBool(HashRunning, isRunning);
        }

        // 脚步声按步频触发
        if (isGrounded && currentMoveAmount > 0.15f && Cursor.lockState == CursorLockMode.Locked)
        {
            stepTimer -= Time.deltaTime;
            if (stepTimer <= 0f)
            {
                stepTimer = isRunning ? runStepInterval : walkStepInterval;
                float vol = isRunning ? footstepVolume * 1.15f : footstepVolume;
                PlayOneShotRandomPitch(footstepClip, vol, 0.92f, 1.08f);
            }
        }
        else
        {
            // 停步后重置为较短起步间隔，下次迈步响应更快
            stepTimer = 0.08f;
        }
    }

    private void PlayOneShotRandomPitch(AudioClip clip, float volume, float minPitch, float maxPitch)
    {
        if (clip == null || audioSource == null) return;
        audioSource.pitch = Random.Range(minPitch, maxPitch);
        audioSource.PlayOneShot(clip, Mathf.Clamp01(volume));
    }

    private static Transform FindChildByName(Transform root, string targetName)
    {
        if (root == null) return null;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child.name == targetName) return child;
            Transform found = FindChildByName(child, targetName);
            if (found != null) return found;
        }
        return null;
    }
}
