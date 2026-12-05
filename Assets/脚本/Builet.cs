using System;
using System.Collections;
using UnityEngine;

public class Builet : MonoBehaviour
{
    [Header("弹道与特效（保留原字段名兼容 Prefab）")]
    [Tooltip("子弹默认飞行速度")]
    public float speed = 80f;
    [Tooltip("未命中时的最长存活时间（秒）")]
    public float lifeTime = 2.5f;
    [Tooltip("击中表面特效（如 P_IMP_Concrete）")]
    public GameObject hitEffect;
    [Tooltip("击中特效销毁时间（秒）")]
    public float effectLifeTime = 2f;

    [Header("音频与调试")]
    [Tooltip("击中墙面音效（留空自动加载 Resources/hitWall）")]
    public AudioClip hitSoundClip;
    [Range(0f, 1f)]
    public float hitSoundVolume = 0.55f;
    [Tooltip("开启后在 Console 打印每次命中物体名称（连发时建议关闭）")]
    public bool enableDebugLog = false;

    private Rigidbody rb;
    private Collider bulletCol;
    private TrailRenderer trail;
    private MeshRenderer[] meshRenderers;
    private ParticleSystem[] childParticles;

    private bool hasHit;
    private bool isPooledInstance;
    private Action<Builet> recycleCallback;
    private Coroutine lifeRoutine;

    // 静态缓存 Resources 里的命中音效，避免每发子弹重复加载
    private static AudioClip cachedDefaultHitClip;
    private static bool triedLoadDefaultHitClip;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        bulletCol = GetComponent<Collider>();
        trail = GetComponentInChildren<TrailRenderer>(true);
        meshRenderers = GetComponentsInChildren<MeshRenderer>(true);
        childParticles = GetComponentsInChildren<ParticleSystem>(true);

        if (!triedLoadDefaultHitClip)
        {
            triedLoadDefaultHitClip = true;
            cachedDefaultHitClip = Resources.Load<AudioClip>("hitWall");
        }
    }

    void Start()
    {
        // 若不是通过对象池 Launch 启动（例如直接 Instantiate），按默认参数发射
        if (!isPooledInstance)
        {
            BeginFlight(speed, lifeTime);
        }
    }

    /// <summary>
    /// 供 Weapon 对象池复用发射
    /// </summary>
    public void Launch(
        Vector3 position,
        Quaternion rotation,
        Action<Builet> onRecycle,
        float speedOverride = -1f,
        float lifeTimeOverride = -1f)
    {
        isPooledInstance = true;
        recycleCallback = onRecycle;

        StopAllCoroutines();
        lifeRoutine = null;
        hasHit = false;

        transform.SetParent(null, false);
        transform.SetPositionAndRotation(position, rotation);
        gameObject.SetActive(true);

        // 先清空旧拖尾再重新开启发射，防止从回收点拉出一条横贯全屏的残影线
        if (trail != null)
        {
            trail.Clear();
            trail.emitting = true;
        }

        SetVisualsAndColliderActive(true);

        float activeSpeed = speedOverride > 0f ? speedOverride : speed;
        float activeLife = lifeTimeOverride > 0f ? lifeTimeOverride : lifeTime;
        BeginFlight(activeSpeed, activeLife);
    }

    private void BeginFlight(float activeSpeed, float activeLife)
    {
        hasHit = false;

        if (rb != null)
        {
            rb.isKinematic = false;
            rb.useGravity = false;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.angularVelocity = Vector3.zero;
            rb.velocity = transform.forward * activeSpeed;
        }

        if (lifeRoutine != null) StopCoroutine(lifeRoutine);
        lifeRoutine = StartCoroutine(AutoExpireRoutine(activeLife));
    }

    private IEnumerator AutoExpireRoutine(float duration)
    {
        yield return new WaitForSeconds(Mathf.Max(0.1f, duration));
        if (!hasHit)
        {
            hasHit = true;
            FinishBulletFlight();
        }
    }

    void OnCollisionEnter(Collision collision)
    {
        if (hasHit) return;
        hasHit = true;

        // 使用 GetContact(0) 替代 collision.contacts[0]，避免每发命中都分配数组
        Vector3 point = transform.position;
        Vector3 normal = -transform.forward;
        if (collision.contactCount > 0)
        {
            ContactPoint contact = collision.GetContact(0);
            point = contact.point;
            normal = contact.normal;
        }

        if (enableDebugLog)
        {
            Debug.Log("子弹击中：" + collision.gameObject.name);
        }

        SpawnHitFeedback(point, normal);
        FinishBulletFlight();
    }

    void OnTriggerEnter(Collider other)
    {
        if (hasHit) return;
        if (other.isTrigger) return;
        hasHit = true;

        if (enableDebugLog)
        {
            Debug.Log("子弹击中(Trigger)：" + other.name);
        }

        Vector3 point = other.ClosestPoint(transform.position);
        SpawnHitFeedback(point, -transform.forward);
        FinishBulletFlight();
    }

    private void SpawnHitFeedback(Vector3 point, Vector3 normal)
    {
        if (hitEffect != null)
        {
            Vector3 pos = point + normal * 0.02f;
            GameObject fx = Instantiate(hitEffect, pos, Quaternion.LookRotation(normal));
            Destroy(fx, effectLifeTime);
        }

        AudioClip clip = hitSoundClip != null ? hitSoundClip : cachedDefaultHitClip;
        if (clip != null)
        {
            PlayHitSoundAtPoint(clip, point, hitSoundVolume);
        }
    }

    /// <summary>
    /// 命中或超时后：立即隐藏弹头并停用碰撞，但等待 TrailRenderer 自然淡出后再回收/销毁
    /// 修复原版 TrailRenderer 挂在子弹根物体上被瞬间 Destroy 导致拖尾消失的问题
    /// </summary>
    private void FinishBulletFlight()
    {
        if (lifeRoutine != null)
        {
            StopCoroutine(lifeRoutine);
            lifeRoutine = null;
        }

        if (rb != null)
        {
            rb.velocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
        }

        SetVisualsAndColliderActive(false);

        float trailWait = 0f;
        if (trail != null)
        {
            trail.emitting = false;
            trailWait = trail.time + 0.04f;
        }

        if (trailWait > 0f)
        {
            StartCoroutine(RecycleAfterTrailFade(trailWait));
        }
        else
        {
            RecycleOrDestroyNow();
        }
    }

    private IEnumerator RecycleAfterTrailFade(float delay)
    {
        yield return new WaitForSeconds(delay);
        RecycleOrDestroyNow();
    }

    private void RecycleOrDestroyNow()
    {
        if (trail != null)
        {
            trail.Clear();
        }

        if (isPooledInstance && recycleCallback != null)
        {
            recycleCallback.Invoke(this);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private void SetVisualsAndColliderActive(bool active)
    {
        if (bulletCol != null) bulletCol.enabled = active;

        if (meshRenderers != null)
        {
            for (int i = 0; i < meshRenderers.Length; i++)
            {
                if (meshRenderers[i] != null) meshRenderers[i].enabled = active;
            }
        }

        if (childParticles != null)
        {
            for (int i = 0; i < childParticles.Length; i++)
            {
                ParticleSystem ps = childParticles[i];
                if (ps == null) continue;

                if (active)
                {
                    ps.Clear();
                    ps.Play();
                }
                else
                {
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
        }
    }

    private static void PlayHitSoundAtPoint(AudioClip clip, Vector3 position, float volume)
    {
        GameObject tempAudio = new GameObject("HitAudioOneShot");
        tempAudio.transform.position = position;

        AudioSource src = tempAudio.AddComponent<AudioSource>();
        src.clip = clip;
        src.volume = Mathf.Clamp01(volume);
        src.pitch = UnityEngine.Random.Range(0.9f, 1.12f);
        src.spatialBlend = 1f;
        src.minDistance = 2f;
        src.maxDistance = 35f;
        src.Play();

        Destroy(tempAudio, clip.length / Mathf.Max(0.5f, src.pitch) + 0.05f);
    }
}
