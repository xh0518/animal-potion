# 动物魔药

PICO Space Program 参赛作品。在魔药工坊用草药研磨、调配六维属性（可爱、优雅、力量、陆地、天空、海洋）各异的魔药，满足客人的需求，看他们变身成对应的动物；动物会解锁图鉴，还可以在种植园种草药，形成「种草药 → 做魔药 → 招待客人」的循环。

- 版本：1.0.0
- 平台：PICO XR（Android，arm64-v8a，minSdk 29，targetSdk 34）
- 包名：`com.tuanjie.transmigrationbureau`

## 获取安装包

本项目使用 **团结引擎（Tuanjie）2022.3.62t19** 构建，VibeLab 云端打包器暂不支持该引擎版本，因此安装包通过 GitHub Release 提供：

- [下载 AnimalPotion-1.0.0.apk](https://github.com/xh0518/animal-potion/releases/tag/v1.0.0)（约 490 MB）

> 该 APK 由本仓库当前源码（`main`）用团结引擎 2022.3.62t19 导出，`android:versionName=1.0.0`、`application-label=动物魔药`。

## 构建方式（本地复现）

1. 安装 **团结引擎 Hub** 与 **Tuanjie 2022.3.62t19**（含 Android Build Support：Android SDK/NDK Tools、OpenJDK）；
2. 依赖包：
   - `com.unity.xr.picoxr` 3.4.0（PICO Unity Integration SDK 3.4.0，随工程以本地包形式引用）
   - `com.unity.xr.interaction.toolkit` 3.2.2-t2
   - `com.unity.render-pipelines.universal` 14.2.0-t1
3. 打开本仓库根目录（Unity/Tuanjie 工程根）；
4. Build Settings 选择 Android，场景顺序：
   1. `Assets/Scenes/BasicScene.unity`（魔药工坊）
   2. `Assets/Scenes/FarmScene.unity`（种植园）
   3. `Assets/Scenes/PotionShopScene.unity`（售卖商店）
5. Player Settings：包名 `com.tuanjie.transmigrationbureau`、Version `1.0.0`、版本号 1、脚本后端 IL2CPP、仅 ARM64；
6. Build（或 `File → Build Settings → Build`）生成 APK，安装到 PICO 头显即可运行。

> 说明：工程 `Library/`、`Temp/`、`Builds/` 等无需提交（已在 `.gitignore`）；Unity 的 `Assets/` 目录与 VibeLab 发布素材目录同名（Windows 不区分大小写），发布用素材由 `.gitignore` 逐文件排除。

## 操作说明

- **抓取**：捏住魔药，朝客人方向甩出完成交付；在工坊捏住草药放到研磨钵。
- **研磨**：把素材放到研磨钵，握拳唤出研磨棒研磨。
- **背包**：左手抬起握拳打开/关闭背包。
- 客人会提出明确需求（例如「可爱 2 以上」）；药水对应属性达标后客人会变成动物并停留 30 秒，未达标动物会直接走掉。
- 种植园：抓取播种，拍一下手掌下雨、手指向下施放太阳。
