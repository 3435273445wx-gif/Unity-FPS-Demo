#if UNITY_EDITOR
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Unity 编辑器一键优化与 GitHub 展示截图工具：
/// 1. 对齐 Gun 到官方插槽 P_LPSP_Inventory、补齐 AudioListener、调优 FOV/射速、生成动态 HUD
/// 2. 支持按 F11 / F12 一键抓取高清截图并自动写入本地 GitHub 仓库的 README.md
/// </summary>
public static class FpsSceneOptimizerEditor
{
    private const string GithubRepoPath = @"D:\Unity-FPS-Demo";
    private const string HipfireImageRelPath = "docs/preview_hipfire.png";
    private const string AdsImageRelPath = "docs/preview_ads.png";

    [MenuItem("Tools/FPS 练习优化/一键优化当前场景（对齐枪位 + 生成HUD + 调优参数）", false, 1)]
    public static void OptimizeCurrentScene()
    {
        StringBuilder log = new StringBuilder();
        PlayerControl player = Object.FindObjectOfType<PlayerControl>();

        if (player == null)
        {
            EditorUtility.DisplayDialog("未找到玩家", "当前打开的场景中没有挂载 PlayerControl 的物体，请先打开 CityNew 场景再运行。", "好的");
            return;
        }

        // 1. 对齐枪械到官方武器插槽 P_LPSP_Inventory
        bool alignedGun = AlignGunInEditor(player, log);

        // 2. 补齐 AudioListener，确保枪声/脚步/命中音效正常播放
        if (Object.FindObjectOfType<AudioListener>() == null)
        {
            Camera playerCam = player.GetComponentInChildren<Camera>();
            GameObject listenerHost = playerCam != null ? playerCam.gameObject : player.gameObject;
            Undo.AddComponent<AudioListener>(listenerHost);
            log.AppendLine("• 已为玩家相机补齐 AudioListener 组件（修复场景无声及 Console 警告）");
        }

        // 3. 优化开镜 FOV（防止 35 度过近导致机瞄透视畸变）
        Undo.RecordObject(player, "Optimize PlayerControl Settings");
        if (player.aimFOV < 40f)
        {
            player.aimFOV = 45f;
            log.AppendLine("• 已将开镜 FOV 调整为 45（可在 PlayerControl 中随时微调）");
        }
        EditorUtility.SetDirty(player);

        // 4. 优化武器射速
        Weapon weapon = player.GetComponent<Weapon>();
        if (weapon != null)
        {
            Undo.RecordObject(weapon, "Optimize Weapon Settings");
            if (Mathf.Approximately(weapon.bulletIntervai, 0.3f))
            {
                weapon.bulletIntervai = 0.12f;
                log.AppendLine("• 已将突击步枪射击间隔调整为 0.12s（更符合自动步枪手感）");
            }
            EditorUtility.SetDirty(weapon);
        }

        // 5. 在场景中生成或更新动态准星与弹药 HUD
        FpsHudController existingHud = Object.FindObjectOfType<FpsHudController>();
        if (existingHud == null)
        {
            GameObject canvasObj = new GameObject("FPS_HUD_Canvas");
            Undo.RegisterCreatedObjectUndo(canvasObj, "Create FPS HUD Canvas");
            FpsHudController.BuildHudHierarchy(canvasObj, player, weapon);
            log.AppendLine("• 已在场景中生成 FPS_HUD_Canvas（动态准星 + 弹药计数 + 换弹进度条）");
        }
        else
        {
            Undo.RecordObject(existingHud, "Bind FPS HUD References");
            existingHud.player = player;
            existingHud.weapon = weapon;
            EditorUtility.SetDirty(existingHud);
            log.AppendLine("• 已自动绑定现有 FpsHudController 到玩家与武器");
        }

        // 6. 若 Build Settings 为空，自动加入当前场景
        Scene activeScene = SceneManager.GetActiveScene();
        if (EditorBuildSettings.scenes.Length == 0 && !string.IsNullOrEmpty(activeScene.path))
        {
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(activeScene.path, true)
            };
            log.AppendLine("• 已将当前场景自动加入 Build Settings");
        }

        EditorSceneManager.MarkSceneDirty(activeScene);

        if (!alignedGun)
        {
            log.AppendLine("• 枪械已位于官方插槽 P_LPSP_Inventory，无需重复移动");
        }

        log.AppendLine("\n提示：按 Ctrl+S 保存场景！进入 Play 模式后按 F11 可截腰射图、按住右键再按 F12 可截开镜图并自动写入 GitHub README。");
        EditorUtility.DisplayDialog("FPS 场景优化完成", log.ToString(), "知道了");
    }

    [MenuItem("Tools/FPS 练习优化/仅对齐枪位到官方插槽（修开镜偏移）", false, 2)]
    public static void AlignGunOnly()
    {
        PlayerControl player = Object.FindObjectOfType<PlayerControl>();
        if (player == null)
        {
            EditorUtility.DisplayDialog("未找到玩家", "当前场景中没有挂载 PlayerControl 的物体。", "好的");
            return;
        }

        StringBuilder log = new StringBuilder();
        bool aligned = AlignGunInEditor(player, log);
        if (aligned)
        {
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorUtility.DisplayDialog("枪位对齐完成", log + "\n按 Ctrl+S 保存场景即可生效。", "好的");
        }
        else
        {
            EditorUtility.DisplayDialog("无需调整", "未检测到偏移的 Gun，或 Gun 已经正确挂载在 P_LPSP_Inventory 下。", "好的");
        }
    }

    [MenuItem("Tools/FPS 练习优化/截取腰射展示图到 GitHub 仓库 _F11", false, 20)]
    public static void CaptureHipfireScreenshot()
    {
        CaptureScreenshotToGithubRepo(HipfireImageRelPath, "腰射与动态准星");
    }

    [MenuItem("Tools/FPS 练习优化/截取开镜展示图到 GitHub 仓库 _F12", false, 21)]
    public static void CaptureAdsScreenshot()
    {
        CaptureScreenshotToGithubRepo(AdsImageRelPath, "开镜瞄准（ADS）");
    }

    private static void CaptureScreenshotToGithubRepo(string relativePath, string label)
    {
        if (!Directory.Exists(GithubRepoPath))
        {
            Debug.LogWarning($"未找到本地 GitHub 仓库目录：{GithubRepoPath}");
            return;
        }

        string fullPath = Path.Combine(GithubRepoPath, relativePath.Replace('/', Path.DirectorySeparatorChar));
        string dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        if (Application.isPlaying)
        {
            // Play 模式下直接抓取完整 Game View（包含动态准星、弹药 HUD 与当前持枪/开镜姿势）
            ScreenCapture.CaptureScreenshot(fullPath);
            Debug.Log($"[FPS 截图] 已捕获「{label}」并保存到：{fullPath}");
        }
        else
        {
            // 编辑模式下从玩家相机离屏渲染一张 1920x1080 场景截图
            Camera cam = Camera.main;
            if (cam == null)
            {
                PlayerControl player = Object.FindObjectOfType<PlayerControl>();
                if (player != null) cam = player.GetComponentInChildren<Camera>();
            }
            if (cam == null) cam = Object.FindObjectOfType<Camera>();

            if (cam == null)
            {
                EditorUtility.DisplayDialog("截图失败", "场景中未找到可用摄像机。", "好的");
                return;
            }

            RenderTexture rt = new RenderTexture(1920, 1080, 24);
            RenderTexture prevTarget = cam.targetTexture;
            RenderTexture prevActive = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;

                Texture2D tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                tex.Apply();

                File.WriteAllBytes(fullPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                Debug.Log($"[FPS 截图] 编辑模式渲染完成，已保存到：{fullPath}");
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                rt.Release();
                Object.DestroyImmediate(rt);
            }
        }

        UpdateReadmeWithScreenshots(relativePath);
    }

    /// <summary>
    /// 自动在 D:\Unity-FPS-Demo\README.md 中插入或刷新“实机截图预览”区块
    /// </summary>
    private static void UpdateReadmeWithScreenshots(string justCapturedRelPath)
    {
        string readmePath = Path.Combine(GithubRepoPath, "README.md");
        if (!File.Exists(readmePath)) return;

        bool hasHip = File.Exists(Path.Combine(GithubRepoPath, HipfireImageRelPath.Replace('/', Path.DirectorySeparatorChar)))
                      || justCapturedRelPath == HipfireImageRelPath;
        bool hasAds = File.Exists(Path.Combine(GithubRepoPath, AdsImageRelPath.Replace('/', Path.DirectorySeparatorChar)))
                      || justCapturedRelPath == AdsImageRelPath;

        StringBuilder section = new StringBuilder();
        section.AppendLine("<!-- SCREENSHOTS_START -->");
        section.AppendLine("## 实机画面预览");
        section.AppendLine();
        if (hasHip)
        {
            section.AppendLine("### 腰射与动态准星 HUD");
            section.AppendLine($"![腰射与动态准星]({HipfireImageRelPath})");
            section.AppendLine();
        }
        if (hasAds)
        {
            section.AppendLine("### 开镜瞄准（ADS）");
            section.AppendLine($"![开镜瞄准]({AdsImageRelPath})");
            section.AppendLine();
        }
        section.Append("<!-- SCREENSHOTS_END -->");

        string content = File.ReadAllText(readmePath, Encoding.UTF8);
        const string startTag = "<!-- SCREENSHOTS_START -->";
        const string endTag = "<!-- SCREENSHOTS_END -->";

        int startIdx = content.IndexOf(startTag);
        int endIdx = content.IndexOf(endTag);

        if (startIdx >= 0 && endIdx > startIdx)
        {
            content = content.Substring(0, startIdx) + section + content.Substring(endIdx + endTag.Length);
        }
        else
        {
            int insertPos = content.IndexOf("## 核心功能与优化亮点");
            if (insertPos >= 0)
            {
                content = content.Insert(insertPos, section + "\n\n");
            }
            else
            {
                content = content + "\n\n" + section + "\n";
            }
        }

        File.WriteAllText(readmePath, content, new UTF8Encoding(false));
        Debug.Log("[FPS 截图] 已自动更新 README.md 图片展示区块，请在 GitHub Desktop 中 Commit + Push。");
    }

    private static bool AlignGunInEditor(PlayerControl player, StringBuilder log)
    {
        Transform inventorySocket = FindChildByName(player.transform, "P_LPSP_Inventory");
        Transform gun = player.weaponTransform != null ? player.weaponTransform : FindChildByName(player.transform, "Gun");

        if (gun == null || inventorySocket == null)
        {
            return false;
        }

        bool changed = false;

        if (gun.parent != inventorySocket)
        {
            for (int i = 0; i < inventorySocket.childCount; i++)
            {
                Transform child = inventorySocket.GetChild(i);
                if (child != gun && child.name.Contains("P_LPSP_WEP_AR"))
                {
                    Undo.RecordObject(child.gameObject, "Disable Duplicate Weapon");
                    child.gameObject.SetActive(false);
                }
            }

            Undo.SetTransformParent(gun, inventorySocket, "Align Gun To Official Socket");
            changed = true;
        }

        if (gun.localPosition != Vector3.zero || gun.localRotation != Quaternion.identity || gun.localScale != Vector3.one)
        {
            Undo.RecordObject(gun, "Reset Gun Local Transform");
            gun.localPosition = Vector3.zero;
            gun.localRotation = Quaternion.identity;
            gun.localScale = Vector3.one;
            changed = true;
        }

        if (player.weaponTransform != gun)
        {
            Undo.RecordObject(player, "Assign Weapon Transform");
            player.weaponTransform = gun;
            EditorUtility.SetDirty(player);
        }

        if (changed)
        {
            log.AppendLine("• 已将 Gun 从 Effector Hand Right 移至官方动画插槽 P_LPSP_Inventory 并归零本地坐标/旋转（彻底修复开镜偏轴）");
        }

        return changed;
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
#endif
