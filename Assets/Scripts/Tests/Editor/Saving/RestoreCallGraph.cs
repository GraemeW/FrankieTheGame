using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Mono.Cecil;
using Mono.Cecil.Cil;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using LowDefMustard.Saving;

namespace Frankie.Tests.Editor
{
    internal sealed class RestoreCallGraph : IDisposable
    {
        // Approach:
        //  - Walks the CIL reachable from saveables' RestoreState / ApplyFinishingTouches
        //      -> notably, they run inside sceneLoaded, where a sync Addressables read can't wait (otherwise locks up)
        //  - Follows direct calls, lambdas (load function pointer) + iterator bodies within the project's (non-test) assemblies;  interface / delegate / event / Unity-message dispatch isn't followed
        //  - Stops at a sink (a sync asset read or task wait), a covered method (built before the load) or a safe caller (only reads once its load is done)

        // Const
        public const string characterPrefabSink = "Frankie.Stats.CharacterPrefabCache::TryGetPrefab"; // Preloaded by SaveRestore's providers, for their saveable types only
        [NoAutoStaticsCleanup] public static readonly IReadOnlyList<string> sinks = new[]
        {
            characterPrefabSink,
            "LowDefMustard.Utils.AddressablesKeyedAssetCache`3::TryGet",
            "UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationHandle::WaitForCompletion",
            "UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationHandle`1::WaitForCompletion",
            "System.Threading.Tasks.Task::Wait", // Blocking on a task (e.g. handle.Task) deadlocks the main thread
            "System.Threading.Tasks.Task`1::get_Result",
            "System.Runtime.CompilerServices.TaskAwaiter::GetResult",
            "System.Runtime.CompilerServices.TaskAwaiter`1::GetResult",
        };
        [NoAutoStaticsCleanup] private static readonly string[] _coveredTypes =
        {
            "LowDefMustard.Utils.AddressablesLookupCache`1", // Every lookup cache is built + waited on in SaveRestore.PrepareForRestore
        };
        [NoAutoStaticsCleanup] private static readonly string[] _safeCallers =
        {
            "Frankie.Inventory.WearablesLink::AttachWearable", // Runs once its wearable load is done ~ TryGet never waits there
        };
        private const string _restoreStateName = nameof(ISaveableBase.RestoreState);
        private const string _finishingTouchesName = nameof(ISaveableBase.ApplyFinishingTouches);

        // State
        private readonly DefaultAssemblyResolver resolver = new();
        private readonly Dictionary<string, ModuleDefinition> modules = new();

        public RestoreCallGraph()
        {
            resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(ISaveableBase).Assembly.GetLoadedAssemblyPath()));
        }

        #region PublicMethods
        public void Dispose()
        {
            foreach (ModuleDefinition module in modules.Values) { module.Dispose(); }
            modules.Clear();
            resolver.Dispose();
        }

        public IEnumerable<MethodDefinition> GetRoots(Type saveableType)
        {
            TypeDefinition typeDefinition = GetTypeDefinition(saveableType);
            if (typeDefinition == null) { return Enumerable.Empty<MethodDefinition>(); }
            return typeDefinition.Methods.Where(method => method.HasBody && ((method.Name == _restoreStateName && method.Parameters.Count == 1) || (method.Name == _finishingTouchesName && method.Parameters.Count == 0)));
        }

        public List<string> FindSinkPaths(MethodDefinition root)
        {
            // One "root -> ... -> sink" path per sink reached
            var paths = new List<string>();
            string rootVisitKey = GetVisitKey(root);
            var parents = new Dictionary<string, string> { { rootVisitKey, null } }; // Visit key -> its caller's visit key
            var names = new Dictionary<string, string> { { rootVisitKey, GetKey(root) } };
            var queue = new Queue<(MethodDefinition method, string visitKey)>();
            queue.Enqueue((root, rootVisitKey));

            while (queue.Count > 0)
            {
                (MethodDefinition method, string visitKey) = queue.Dequeue();
                foreach (MethodReference callee in GetCallees(method))
                {
                    string calleeVisitKey = GetVisitKey(callee);
                    if (!parents.TryAdd(calleeVisitKey, visitKey)) { continue; }
                    string calleeKey = GetKey(callee);
                    names[calleeVisitKey] = calleeKey;

                    if (sinks.Contains(calleeKey)) { paths.Add(BuildPath(parents, names, calleeVisitKey)); continue; }
                    if (_safeCallers.Contains(calleeKey) || _coveredTypes.Contains(GetTypeKey(callee))) { continue; }
                    if (!IsProjectAssembly(callee.DeclaringType.Scope)) { continue; }

                    MethodDefinition calleeDefinition = callee.GetElementMethod().Resolve();
                    if (calleeDefinition is { HasBody: true }) { queue.Enqueue((calleeDefinition, calleeVisitKey)); }
                }
            }
            return paths;
        }
        #endregion

        #region PrivateMethods
        private TypeDefinition GetTypeDefinition(Type type)
        {
            string assemblyPath = type.Assembly.GetLoadedAssemblyPath();
            if (!modules.TryGetValue(assemblyPath, out ModuleDefinition module))
            {
                module = ModuleDefinition.ReadModule(assemblyPath, new ReaderParameters { AssemblyResolver = resolver });
                modules[assemblyPath] = module;
            }
            return module.GetType(type.FullName?.Replace('+', '/'));
        }

        private static IEnumerable<MethodReference> GetCallees(MethodDefinition method)
        {
            foreach (Instruction instruction in method.Body.Instructions)
            {
                if (instruction.Operand is MethodReference callee) { yield return callee; } // call / callvirt / newobj / ldftn (lambdas)
            }

            // An iterator's body lives in its compiler-generated state machine
            CustomAttribute stateMachine = method.CustomAttributes.FirstOrDefault(attribute => attribute.AttributeType.FullName == typeof(IteratorStateMachineAttribute).FullName);
            if (stateMachine?.ConstructorArguments.FirstOrDefault().Value is TypeReference stateMachineType)
            {
                MethodDefinition moveNext = stateMachineType.Resolve()?.Methods.FirstOrDefault(candidate => candidate.Name == "MoveNext");
                if (moveNext != null) { yield return moveNext; }
            }
        }

        private static bool IsProjectAssembly(IMetadataScope scope)
        {
            string assemblyName = scope is ModuleDefinition module ? module.Assembly.Name.Name : scope.Name;
            return (assemblyName.StartsWith("Frankie", StringComparison.Ordinal) || assemblyName.StartsWith("LowDefMustard", StringComparison.Ordinal)) && !assemblyName.Contains(".Tests");
        }

        private static string GetTypeKey(MethodReference method) => method.DeclaringType.GetElementType().FullName;
        private static string GetKey(MethodReference method) => $"{GetTypeKey(method)}::{method.Name}"; // Matches sinks / safe callers across overloads + generic instances
        private static string GetVisitKey(MethodReference method) => $"{GetKey(method)}({string.Join(",", method.GetElementMethod().Parameters.Select(parameter => parameter.ParameterType.FullName))})"; // One visit per overload

        private static string BuildPath(Dictionary<string, string> parents, Dictionary<string, string> names, string sinkVisitKey)
        {
            var steps = new List<string>();
            for (string step = sinkVisitKey; step != null; step = parents[step]) { steps.Add(names[step]); }
            steps.Reverse();
            return string.Join(" -> ", steps);
        }
        #endregion
    }
}
