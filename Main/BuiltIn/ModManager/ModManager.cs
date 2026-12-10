using Sirenix.OdinInspector;
using VMFramework.Core;
using VMFramework.Procedure;

[ManagerCreationProvider(ManagerType.ResourcesCore)]
public class ModManager : ManagerBehaviour<ModManager>
{
    public static string modFolderPath => CommonFolders.PersistentDataPath.PathCombine("Mods");

    private void Start()
    {
    }

    [Button("Open Mod Folder")]
    public static void OpenModFolder()
    {
        UnityEngine.Debug.Log("Mods文件夹:" + modFolderPath);
        modFolderPath.OpenDirectoryInExplorer(true);
    }

    [Button]
    public static void Test()
    {
        foreach (var filePath in modFolderPath.GetAllFilesPath())
        {
            if (filePath.EndsWith(".dll") == false)
            {
                continue;
            }

            UnityEngine.Debug.LogWarning(filePath);

#if UNITY_6000_6_OR_NEWER
            var assembly = UnityEngine.Assemblies.CurrentAssemblies.LoadFromPath(filePath);
#else
            var assembly = System.Reflection.Assembly.LoadFrom(filePath);
#endif

            var classType = assembly.GetType("TestMod.TestMod");

            var methodType = classType.GetMethod("Test");

            methodType.Invoke(null, null);
        }
    }
}
