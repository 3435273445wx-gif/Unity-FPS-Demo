using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Weapon : MonoBehaviour
{
    [Header("基础引用（保留原字段名以兼容场景配置）")]
    [Tooltip("枪口发射点")]
    public GameObject FirePoint;
    [Tooltip("子弹预制体")]
    public GameObject BulletPer;
    [Tooltip("枪口火光预制体（可选）")]
    public GameObject Fireper;
    [Tooltip("射击时间间隔（秒），突击步枪建议 0.1~0.14")]
    public float bulletIntervai = 0.12f;
    [Tooltip("准星射线最大检测距离")]
    public float aimDistance = 200f;

    [Header("弹匣与换弹")]
    [Tooltip("单弹匣容量")]
    public int magazineSize = 30;
    [Tooltip("初始备弹数量")]
    public int reserveAmmo = 120;
    [Tooltip("换弹耗时（秒）")]
    public float reloadTime = 2.0f;
    [Tooltip("弹匣打空后是否自动换弹")]
    public bool autoReloadWhenEmpty = true;

    [Header("射击手感与弹道")]
    [Tooltip("覆盖子弹飞行速度（<= 0 时使用子弹 Prefab 自带速度）")]
    public float bulletSpeedOverride = 80f;
    [Tooltip("覆盖子弹存活时间（<= 0 时使用子弹 Prefab 自带时间）")]
    public float bulletLifeTimeOverride = 2.5f;
    [Tooltip("准星汇聚最小安全距离，避免贴墙射击时子弹偏折")]
    public float minAimConvergenceDistance = 1.8f;
    [Tooltip("腰射随机散布角度（度）")]
    public float hipSpreadAngle = 1.1f;
    [Tooltip("开镜随机散布角度（度）")]
    public float aimSpreadAngle = 0.12f;
    [Tooltip("单发垂直后坐力上跳角度")]
    public float recoilPitch = 1.35f;
    [Tooltip("单发水平随机抖动范围")]
    public float recoilYawRange = 0.45f;
    [Tooltip("开镜时的后坐力倍率")]
    [Range(0.1f, 1f)]
    public float aimRecoilMultiplier = 0.5f;
    [Tooltip("枪口火光存留时间（秒）")]
    public float muzzleFlashLifeTime = 0.12f;
    [Tooltip("子弹对象池预热数量")]
    public int initialPoolSize = 20;

    [Header("音效设置（留空自动从 Resources 加载）")]
    public AudioClip fireClip;
    public AudioClip reloadClip;
    public AudioClip emptyClip;
    [Range(0f, 1f)]
    public float fireVolume = 0.7f;
    [Range(0f, 1f)]
    public float reloadVolume = 0.65f;
    [Range(0f, 1f)]
    public float emptyVolume = 0.5f;

    // 对外状态与事件，供 HUD 与角色控制器读取
    public int CurrentAmmo => currentAmmo;
    public int MagazineSize => magazineSize;
    public int ReserveAmmo => reserveAmmo;
    public bool IsReloading => isReloading;
    public float ReloadProgress => reloadProgress;

    public event Action OnFired;
    public event Action OnAmmoChanged;
    public event Action<bool> OnReloadStateChanged;

    private int currentAmmo;
    private bool isReloading;
    private float reloadProgress;
    private float fireTimer;
    private float emptyClickCooldown;

    // 缓存组件，避免开火时频繁 GetComponent
    private Camera cam;
    private PlayerControl playerControl;
    private Animator characterAnimator;
    private int actionsLayerIndex = -1;
    private AudioSource weaponAudioSource;
    private Collider[] playerColliders;

    // 预分配射线检测数组与子弹对象池，消除连发 GC 尖峰
    private readonly RaycastHit[] raycastHitBuffer = new RaycastHit[16];
    private readonly Queue<Builet> bulletPool = new Queue<Builet>();
    private Transform poolRoot;
    private bool bulletPrefabSupportsPool;

    // 动画状态哈希
    private static readonly int HashFire = Animator.StringToHash("Fire");
    private static readonly int HashFireEmpty = Animator.StringToHash("Fire Empty");
    private static readonly int HashReload = Animator.StringToHash("Reload");
    private static readonly int HashReloadEmpty = Animator.StringToHash("Reload Empty");

    void Awake()
    {
        playerControl = GetComponent<PlayerControl>();
        characterAnimator = GetComponentInChildren<Animator>();
        if (characterAnimator != null)
        {
            actionsLayerIndex = characterAnimator.GetLayerIndex("Layer Actions");
        }

        // 独立创建一个武器专用 AudioSource，避免被脚步声的 pitch 改动互相干扰
        weaponAudioSource = gameObject.AddComponent<AudioSource>();
        weaponAudioSource.playOnAwake = false;
        weaponAudioSource.spatialBlend = 0f;

        if (fireClip == null) fireClip = Resources.Load<AudioClip>("旋风AK47");
        if (reloadClip == null) reloadClip = Resources.Load<AudioClip>("check");
        if (emptyClip == null) emptyClip = Resources.Load<AudioClip>("check");

        currentAmmo = Mathf.Max(1, magazineSize);
    }

    void Start()
    {
        cam = playerControl != null && playerControl.PlayerCamera != null
            ? playerControl.PlayerCamera
            : GetComponentInChildren<Camera>();
        if (cam == null) cam = Camera.main;

        // 一次性缓存玩家所有碰撞体，不再每次开火遍历查找
        playerColliders = GetComponentsInChildren<Collider>(true);

        // 立即允许打第一发
        fireTimer = bulletIntervai;

        InitBulletPool();
        OnAmmoChanged?.Invoke();
    }

    void Update()
    {
        fireTimer += Time.deltaTime;
        if (emptyClickCooldown > 0f) emptyClickCooldown -= Time.deltaTime;

        // 鼠标未锁定时不能操作武器
        if (Cursor.lockState != CursorLockMode.Locked) return;

        // 刚点击左键重新锁定鼠标的那一帧不要误开枪
        if (playerControl != null && playerControl.JustRelockedThisFrame) return;

        // R 键主动换弹
        if (Input.GetKeyDown(KeyCode.R))
        {
            TryStartReload();
        }

        if (isReloading) return;

        // 按住左键连续射击
        if (Input.GetMouseButton(0) && fireTimer >= bulletIntervai)
        {
            if (currentAmmo > 0)
            {
                fireTimer = 0f;
                Fire();
            }
            else
            {
                if (autoReloadWhenEmpty && reserveAmmo > 0)
                {
                    TryStartReload();
                }
                else if (emptyClickCooldown <= 0f)
                {
                    emptyClickCooldown = 0.35f;
                    PlayWeaponSound(emptyClip, emptyVolume, 0.95f, 1.05f);
                }
            }
        }
    }

    void OnDestroy()
    {
        if (poolRoot != null)
        {
            Destroy(poolRoot.gameObject);
        }
    }

    public void TryStartReload()
    {
        if (isReloading) return;
        if (currentAmmo >= magazineSize) return;
        if (reserveAmmo <= 0) return;

        StartCoroutine(ReloadRoutine());
    }

    private IEnumerator ReloadRoutine()
    {
        isReloading = true;
        reloadProgress = 0f;
        OnReloadStateChanged?.Invoke(true);

        bool isEmptyReload = currentAmmo <= 0;
        PlayActionAnimation(isEmptyReload ? HashReloadEmpty : HashReload);
        PlayWeaponSound(reloadClip, reloadVolume, 0.95f, 1.02f);

        float elapsed = 0f;
        float duration = Mathf.Max(0.2f, reloadTime);
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            reloadProgress = Mathf.Clamp01(elapsed / duration);
            yield return null;
        }

        int needed = magazineSize - currentAmmo;
        int taken = Mathf.Min(needed, reserveAmmo);
        currentAmmo += taken;
        reserveAmmo -= taken;

        isReloading = false;
        reloadProgress = 0f;
        PlayWeaponSound(reloadClip, reloadVolume * 0.85f, 1.08f, 1.15f);

        OnAmmoChanged?.Invoke();
        OnReloadStateChanged?.Invoke(false);
    }

    private void Fire()
    {
        if (FirePoint == null || BulletPer == null)
        {
            Debug.LogWarning("Weapon：FirePoint 或 BulletPer 没有赋值！");
            return;
        }

        currentAmmo--;

        // 1. 计算准星指向点（自动忽略玩家自身碰撞体，且防止贴墙反向）
        Vector3 targetPoint = GetAimTargetPoint();

        // 2. 从枪口出发朝目标点飞行，并叠加腰射/开镜散布
        Vector3 spawnPos = FirePoint.transform.position;
        Vector3 dir = (targetPoint - spawnPos).normalized;
        dir = ApplySpread(dir);
        Quaternion spawnRot = Quaternion.LookRotation(dir);

        // 3. 从对象池取出或实例化子弹
        SpawnBullet(spawnPos, spawnRot);

        // 4. 枪口火光
        if (Fireper != null)
        {
            GameObject fire = Instantiate(Fireper, spawnPos, FirePoint.transform.rotation, FirePoint.transform);
            Destroy(fire, muzzleFlashLifeTime);
        }

        // 5. 触发开火音效、手部动画与镜头后坐力
        PlayWeaponSound(fireClip, fireVolume, 0.94f, 1.06f);
        PlayActionAnimation(currentAmmo <= 0 ? HashFireEmpty : HashFire);

        if (playerControl != null)
        {
            float recoilMult = playerControl.IsAiming ? aimRecoilMultiplier : 1f;
            float pitch = recoilPitch * recoilMult;
            float yaw = UnityEngine.Random.Range(-recoilYawRange, recoilYawRange) * recoilMult;
            playerControl.ApplyRecoil(pitch, yaw);
        }

        OnAmmoChanged?.Invoke();
        OnFired?.Invoke();

        // 打完最后一发且还有备弹时自动开始换弹
        if (currentAmmo <= 0 && autoReloadWhenEmpty && reserveAmmo > 0)
        {
            TryStartReload();
        }
    }

    private Vector3 GetAimTargetPoint()
    {
        if (cam == null)
        {
            return FirePoint.transform.position + FirePoint.transform.forward * aimDistance;
        }

        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        int hitCount = Physics.RaycastNonAlloc(ray, raycastHitBuffer, aimDistance, ~0, QueryTriggerInteraction.Ignore);

        float closestDist = float.MaxValue;
        Vector3 closestPoint = ray.GetPoint(aimDistance);
        bool foundValidHit = false;

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = raycastHitBuffer[i];
            if (hit.collider == null) continue;

            // 跳过玩家自身的所有碰撞体，防止准星打到自己
            if (hit.collider.transform.IsChildOf(transform.root)) continue;

            if (hit.distance < closestDist)
            {
                closestDist = hit.distance;
                closestPoint = hit.point;
                foundValidHit = true;
            }
        }

        // 如果目标极近（贴墙），使用最小安全汇聚点避免子弹从枪口斜飞甚至倒飞
        if (foundValidHit && closestDist < minAimConvergenceDistance)
        {
            return ray.GetPoint(minAimConvergenceDistance);
        }

        return foundValidHit ? closestPoint : ray.GetPoint(aimDistance);
    }

    private Vector3 ApplySpread(Vector3 baseDirection)
    {
        float aimRatio = playerControl != null ? playerControl.AimValue : 0f;
        float spreadAngle = Mathf.Lerp(hipSpreadAngle, aimSpreadAngle, aimRatio);

        // 移动或空中时略微增大腰射散布
        if (playerControl != null && !playerControl.IsAiming)
        {
            spreadAngle += playerControl.MoveAmount * 0.45f;
            if (!playerControl.IsGrounded) spreadAngle += 1.0f;
        }

        if (spreadAngle <= 0.001f) return baseDirection;

        float randPitch = UnityEngine.Random.Range(-spreadAngle, spreadAngle);
        float randYaw = UnityEngine.Random.Range(-spreadAngle, spreadAngle);
        return (Quaternion.Euler(randPitch, randYaw, 0f) * baseDirection).normalized;
    }

    private void InitBulletPool()
    {
        if (BulletPer == null) return;
        bulletPrefabSupportsPool = BulletPer.GetComponent<Builet>() != null;
        if (!bulletPrefabSupportsPool) return;

        poolRoot = new GameObject("BulletPool").transform;

        int prewarmCount = Mathf.Clamp(initialPoolSize, 4, 60);
        for (int i = 0; i < prewarmCount; i++)
        {
            Builet b = CreatePooledBulletInstance();
            bulletPool.Enqueue(b);
        }
    }

    private Builet CreatePooledBulletInstance()
    {
        GameObject obj = Instantiate(BulletPer, poolRoot);
        obj.SetActive(false);

        // 只在创建对象池实例时设置一次忽略玩家碰撞，避免每次开火重复遍历
        Collider bulletCol = obj.GetComponent<Collider>();
        if (bulletCol != null && playerColliders != null)
        {
            for (int i = 0; i < playerColliders.Length; i++)
            {
                if (playerColliders[i] != null)
                {
                    Physics.IgnoreCollision(bulletCol, playerColliders[i], true);
                }
            }
        }

        return obj.GetComponent<Builet>();
    }

    private void SpawnBullet(Vector3 pos, Quaternion rot)
    {
        if (bulletPrefabSupportsPool)
        {
            Builet bullet = bulletPool.Count > 0 ? bulletPool.Dequeue() : CreatePooledBulletInstance();
            if (bullet != null)
            {
                bullet.Launch(pos, rot, ReturnBulletToPool, bulletSpeedOverride, bulletLifeTimeOverride);
                return;
            }
        }

        // 兜底逻辑：若用户替换为不含 Builet 脚本的自定义子弹，仍可正常发射
        GameObject fallback = Instantiate(BulletPer, pos, rot);
        Collider fallbackCol = fallback.GetComponent<Collider>();
        if (fallbackCol != null && playerColliders != null)
        {
            for (int i = 0; i < playerColliders.Length; i++)
            {
                if (playerColliders[i] != null)
                {
                    Physics.IgnoreCollision(fallbackCol, playerColliders[i], true);
                }
            }
        }
    }

    private void ReturnBulletToPool(Builet bullet)
    {
        if (bullet == null) return;
        if (poolRoot == null)
        {
            Destroy(bullet.gameObject);
            return;
        }

        bullet.gameObject.SetActive(false);
        bullet.transform.SetParent(poolRoot, false);
        bulletPool.Enqueue(bullet);
    }

    private void PlayActionAnimation(int stateHash)
    {
        if (characterAnimator == null || actionsLayerIndex < 0) return;
        if (characterAnimator.HasState(actionsLayerIndex, stateHash))
        {
            characterAnimator.CrossFadeInFixedTime(stateHash, 0.02f, actionsLayerIndex, 0f);
        }
    }

    private void PlayWeaponSound(AudioClip clip, float volume, float minPitch, float maxPitch)
    {
        if (clip == null || weaponAudioSource == null) return;
        weaponAudioSource.pitch = UnityEngine.Random.Range(minPitch, maxPitch);
        weaponAudioSource.PlayOneShot(clip, Mathf.Clamp01(volume));
    }
}
