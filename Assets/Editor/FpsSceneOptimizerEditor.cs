#if UNITY_EDITOR
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Unity 编辑器一键优化工具：
/// 将手动偏移的 Gun 对齐回官方插槽 P_LPSP_Inventory、调优开镜 FOV 与射速、并在场景中生成可编辑的动态准星 HUD
/// </summary>
public static class FpsSceneOptimizerEditor
{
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

        // 2. 优化开镜 FOV（防止 35 度过近导致机瞄透视畸变）
        Undo.RecordObject(player, "Optimize PlayerControl Settings");
        if (player.aimFOV < 40f)
        {
            player.aimFOV = 45f;
            log.AppendLine("• 已将开镜 FOV 从过小值调整为 45（可在 PlayerControl 中随时微调）");
        }
        EditorUtility.SetDirty(player);

        // 3. 优化武器射速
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

        // 4. 在场景中生成或更新动态准星与弹药 HUD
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

        // 5. 若 Build Settings 为空，自动加入当前场景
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

        log.AppendLine("\n提示：别忘了按 Ctrl+S 保存场景！运行后也可在 PlayerControl 的“开镜与枪位对齐”栏实时微调开镜位置。");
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
            // 关闭插槽下原本停用的同名步枪，避免重复显示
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
