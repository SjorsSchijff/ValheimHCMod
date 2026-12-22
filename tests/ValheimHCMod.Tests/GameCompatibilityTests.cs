using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Xunit;

namespace ValheimHCMod.Tests
{
    /// <summary>
    /// Checks the built plugin against the installed game, because a Valheim update can change a patched
    /// method and stop the plugin from loading while everything still compiles.
    /// </summary>
    public sealed class GameCompatibilityTests
    {
        private sealed class RequiresGameFactAttribute : FactAttribute
        {
            public RequiresGameFactAttribute()
            {
                if (FindManagedDir() == null)
                    Skip = "Valheim is not installed; set VALHEIM_MANAGED to its Managed folder.";
            }
        }

        private static string? FindManagedDir()
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            const string common = "steamapps/common/Valheim";
            var candidates = new[]
            {
                Environment.GetEnvironmentVariable("VALHEIM_MANAGED"),
                Path.Combine(home, "Library/Application Support/Steam", common, "Valheim.app/Contents/Resources/Data/Managed"),
                Path.Combine(home, ".local/share/Steam", common, "valheim_Data/Managed"),
                Path.Combine(@"C:\Program Files (x86)\Steam", common, "valheim_Data/Managed")
            };
            return candidates.FirstOrDefault(dir => dir != null && File.Exists(Path.Combine(dir, "assembly_valheim.dll")));
        }

        private static ModuleDefinition LoadPlugin()
        {
            string path = typeof(GameCompatibilityTests).Assembly
                .GetCustomAttributes<AssemblyMetadataAttribute>()
                .Single(a => a.Key == "PluginDll").Value!;

            var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(FindManagedDir()!);
            return ModuleDefinition.ReadModule(path, new ReaderParameters { AssemblyResolver = resolver });
        }

        [RequiresGameFact]
        public void EveryReferencedGameMemberExists()
        {
            using var plugin = LoadPlugin();
            var missing = new List<string>();

            foreach (var member in plugin.GetMemberReferences())
            {
                try
                {
                    object? resolved = member is MethodReference method ? method.Resolve() : ((FieldReference)member).Resolve();
                    if (resolved == null)
                        missing.Add(member.FullName);
                }
                catch (AssemblyResolutionException)
                {
                    // BepInEx and Harmony do not ship with the game.
                }
            }

            Assert.Empty(missing);
        }

        /// <summary>
        /// A field can still exist but have become a constant or changed type, which only fails when the code runs.
        /// </summary>
        [RequiresGameFact]
        public void EveryGameFieldIsStillUsableTheWayThePluginUsesIt()
        {
            using var plugin = LoadPlugin();
            var problems = new List<string>();
            int fields = 0;

            foreach (var method in plugin.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody))
            {
                foreach (var instruction in method.Body.Instructions)
                {
                    if (instruction.Operand is not FieldReference reference || reference.DeclaringType.Scope == plugin)
                        continue;

                    FieldDefinition? field;
                    try
                    {
                        field = reference.Resolve();
                    }
                    catch (AssemblyResolutionException)
                    {
                        continue; // BepInEx and Harmony do not ship with the game.
                    }

                    fields++;
                    bool usedAsStatic = instruction.OpCode.Code is Code.Ldsfld or Code.Ldsflda or Code.Stsfld;
                    if (field == null || field.IsLiteral || field.IsStatic != usedAsStatic ||
                        (!reference.DeclaringType.IsGenericInstance && // there the type is written as "!0" instead of its name
                         field.FieldType.FullName != reference.FieldType.FullName))
                        problems.Add($"{method.DeclaringType.Name}.{method.Name} -> {reference.FullName}");
                }
            }

            Assert.Empty(problems);
            Assert.True(fields > 10, $"Only {fields} field uses found; the test is not looking at the plugin properly.");
        }

        [RequiresGameFact]
        public void EveryAttributePatchMatchesExactlyOneGameMethod()
        {
            using var plugin = LoadPlugin();
            var problems = new List<string>();
            int patches = 0;

            foreach (var type in plugin.GetTypes())
            {
                var onType = HarmonyPatches(type);
                if (onType.Count == 0)
                    continue;

                var onMethods = type.Methods.Where(m => HarmonyPatches(m).Count > 0).ToList();
                var targets = onMethods.Count > 0
                    ? onMethods.Select(m => (Label: $"{type.Name}.{m.Name}", Attributes: onType.Concat(HarmonyPatches(m))))
                    : new[] { (Label: type.Name, Attributes: onType.AsEnumerable()) };

                foreach (var (label, attributes) in targets)
                {
                    var arguments = attributes.SelectMany(a => a.ConstructorArguments).Select(a => a.Value).ToList();
                    string? name = arguments.OfType<string>().SingleOrDefault();
                    if (name == null)
                        continue; // Looked up at runtime; covered below.

                    var target = arguments.OfType<TypeReference>().Single().Resolve();
                    var parameterTypes = arguments.OfType<CustomAttributeArgument[]>().SingleOrDefault()
                        ?.Select(a => ((TypeReference)a.Value).FullName);

                    int matches = target.Methods.Count(m => m.Name == name &&
                        (parameterTypes == null || m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(parameterTypes)));

                    patches++;
                    if (matches != 1)
                        problems.Add($"{label} -> {target.Name}.{name}: {matches} matches");
                }
            }

            Assert.Empty(problems);
            Assert.True(patches > 10, $"Only {patches} patches found; the test is not looking at the plugin properly.");
        }

        [RequiresGameFact]
        public void RuntimeLookedUpMethodsHaveTheExpectedShape()
        {
            using var game = ModuleDefinition.ReadModule(Path.Combine(FindManagedDir()!, "assembly_valheim.dll"));

            var addItem = game.GetType("Inventory").Methods
                .Where(m => m.Name == "AddItem" && m.Parameters.Count > 0 && m.Parameters[0].ParameterType.Name == "ItemData")
                .ToList();
            Assert.Equal(3, addItem.Count);
            Assert.All(addItem, m => Assert.Equal("item", m.Parameters[0].Name));
            Assert.All(addItem, m => Assert.Equal("Boolean", m.ReturnType.Name));

            Assert.Single(game.GetType("ItemDrop/ItemData").Methods, m => m.Name == "GetTooltip" &&
                m.Parameters.Any(p => p.Name == "item") && m.Parameters.Any(p => p.Name == "crafting"));
        }

        private static List<CustomAttribute> HarmonyPatches(Mono.Cecil.ICustomAttributeProvider provider)
        {
            return provider.CustomAttributes.Where(a => a.AttributeType.Name == "HarmonyPatch").ToList();
        }
    }
}
