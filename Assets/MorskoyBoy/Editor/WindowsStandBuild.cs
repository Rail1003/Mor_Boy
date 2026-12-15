#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MorskoyBoy.EditorTools
{
    public static class WindowsStandBuild
    {
        const string ExecutableName = "MorskoyBoy.exe";

        [MenuItem("Морской бой/Собрать Windows для стенда")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new BuildFailedException("Остановите Play Mode перед сборкой.");

            Scene battle = SceneManager.GetSceneByPath(SceneBuilder.ScenePath);
            if (battle.IsValid() && battle.isDirty)
                throw new BuildFailedException("Сохраните изменения в Battle перед сборкой.");

            const BuildTarget target = BuildTarget.StandaloneWindows64;
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
                throw new BuildFailedException("В Unity Hub установите Windows Build Support для текущей версии Unity.");

            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds",
                "MorskoyBoy-Stand-Win64-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")));
            Directory.CreateDirectory(directory);

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { SceneBuilder.ScenePath },
                locationPathName = Path.Combine(directory, ExecutableName),
                target = target,
                subtarget = (int)StandaloneBuildSubtarget.Player,
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Сборка стенда завершилась со статусом " + report.summary.result);

            WriteLaunchFiles(directory);
            Debug.Log("Morskoy Boy: сборка готова в " + directory);
        }

        static void WriteLaunchFiles(string directory)
        {
            File.WriteAllText(Path.Combine(directory, "Run-4DoF.cmd"),
                "@echo off\r\n" +
                "start \"\" /D \"%~dp0.\" \"%~dp0" + ExecutableName + "\" " + PlatformAdapter.EnableCommandLineFlag + "\r\n",
                Encoding.ASCII);
            File.WriteAllText(Path.Combine(directory, "README-Stand.txt"),
                "Morskoy Boy / Windows x64\r\n\r\n" +
                "На ПК стенда нужны активный OpenXR runtime гарнитуры, MOZA Pit House для руля, " +
                "bHaptics Player с подключённым жилетом и X-DOF для платформы. " +
                "Джойстик Thrustmaster T.16000M подключается к ПК по USB. Проверьте его оси и курок в joy.cpl.\r\n" +
                "Скопируйте папку билда целиком. Unity на ПК стенда не нужен.\r\n\r\n" +
                "Включите вывод из игры (Настройки → Вывод 4DoF) или запустите Run-4DoF.cmd. " +
                "В X-DOF выберите COM-порт платформы, подключитесь и откройте захват с ключом 2DOFMemoryDataGrabber. " +
                "Подготовив платформу, вернитесь в игру и выберите Настройки → Тест наклона 4DoF. " +
                "Игра плавно проверяет тангаж и крен и возвращается к нулевой команде.\r\n\r\n" +
                "MOZA в бою: штурвал задаёт поворот, газ — ход вперёд, тормоз — ход назад. " +
                "Без нажатия педалей корабль сбрасывает ход. В главном меню левый и правый лепестки меняют режим боя. " +
                "Крестовина вверх/вниз и START — выбор в меню, MENU — пауза.\r\n" +
                "Thrustmaster: наклон ручки перемещает прицел, курок даёт залп. Отпущенная ручка удерживает направление прицела. " +
                "Для проверки без MOZA есть W/S и A/D, без джойстика — мышь и ЛКМ или указка и курок VR.\r\n" +
                "Центровка кресла: C, N на ободе MOZA или пункт меню. Игра плавно обнуляет команды 4DoF и " +
                "держит нейтраль до повторного нажатия. Смотрите прямо, пока игра совмещает обзор с креслом. " +
                "На экране платформы показано состояние команды.\r\n\r\n" +
                "F8 пишет статус камеры, MOZA, джойстика, жилета и вывода X-DOF в Player.log. " +
                "F9 проверяет прямой импульс TactSuit Air, F10 — эффект попадания.\r\n\r\n" +
                "Папка лога: %USERPROFILE%\\AppData\\LocalLow\\" + PlayerSettings.companyName +
                "\\" + PlayerSettings.productName + "\\Player.log\r\n",
                new UTF8Encoding(true));
        }
    }
}
#endif
