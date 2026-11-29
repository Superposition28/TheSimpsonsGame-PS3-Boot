using System.Runtime.CompilerServices;

namespace TheSimpsonsGame.Boot.Scripting;

/// <summary>
/// Implements a <c>tolua++</c>-compatible class/instance/ubox/ownership runtime
/// directly on top of the native Lua 5.0.2 VM (<see cref="LuaVm"/>).
/// </summary>
public sealed class ToluaRuntime
{
    private const string UboxRegistryKey = "tolua_ubox";
    private const string PeersRegistryKey = "tolua_peers";

    private sealed class ReferenceComparer : IEqualityComparer<object>
    {
        public static readonly ReferenceComparer Instance = new();
        public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);
        public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
    }

    public sealed class ClassDescriptor
    {
        public string Name { get; }
        public string? BaseName { get; }
        public Dictionary<string, Func<LuaVm, int>> Methods { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, Func<LuaVm, object, int>> PropertyGetters { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, Action<LuaVm, object, int>> PropertySetters { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, double> NumericConstants { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> StringConstants { get; } = new(StringComparer.Ordinal);

        internal ClassDescriptor(string name, string? baseName)
        {
            Name = name;
            BaseName = baseName;
        }
    }

    public sealed class ClassBuilder
    {
        private readonly ToluaRuntime _runtime;
        private readonly ClassDescriptor _desc;

        internal ClassBuilder(ToluaRuntime runtime, ClassDescriptor desc)
        {
            _runtime = runtime;
            _desc = desc;
        }

        public ClassBuilder AddMethod(string name, Func<LuaVm, int> handler)
        {
            _desc.Methods[name] = handler;
            return this;
        }

        public ClassBuilder AddConstant(string name, double value)
        {
            _desc.NumericConstants[name] = value;
            return this;
        }

        public ClassBuilder AddConstant(string name, string value)
        {
            _desc.StringConstants[name] = value;
            return this;
        }

        public ClassBuilder AddProperty(string name, Func<LuaVm, object, int> getter, Action<LuaVm, object, int>? setter = null)
        {
            _desc.PropertyGetters[name] = getter;
            if (setter != null) _desc.PropertySetters[name] = setter;
            return this;
        }

        public void Commit() => _runtime.CommitClass(_desc);
    }

    private readonly LuaVm _vm;
    private readonly Dictionary<string, ClassDescriptor> _classes = new(StringComparer.Ordinal);
    private readonly Dictionary<nint, object> _handleToObject = new();
    private readonly Dictionary<object, nint> _objectToHandle = new(ReferenceComparer.Instance);
    private readonly HashSet<nint> _luaOwnedHandles = new();
    private readonly Dictionary<nint, string> _handleClassNames = new();
    private nint _nextHandle = 1;

    public LuaVm Vm => _vm;

    public ToluaRuntime(LuaVm vm)
    {
        _vm = vm;
        InitializeToluaTables();
        RegisterToluaModule();
    }

    private void InitializeToluaTables()
    {
        // Weak-valued ubox table mapping handle lightuserdata -> boxed instance userdata
        _vm.PushString(UboxRegistryKey);
        _vm.NewTable();
        _vm.NewTable();
        _vm.PushString("__mode");
        _vm.PushString("v");
        _vm.RawSet(-3);
        _vm.SetMetatable(-2);
        _vm.RawSet(LuaNative.LUA_REGISTRYINDEX);

        // Weak-keyed peer table mapping userdata -> Lua peer table
        _vm.PushString(PeersRegistryKey);
        _vm.NewTable();
        _vm.NewTable();
        _vm.PushString("__mode");
        _vm.PushString("k");
        _vm.RawSet(-3);
        _vm.SetMetatable(-2);
        _vm.RawSet(LuaNative.LUA_REGISTRYINDEX);
    }

    private void RegisterToluaModule()
    {
        _vm.NewTable();

        _vm.PushString("takeownership");
        _vm.PushManagedClosure(ToluaTakeOwnership);
        _vm.RawSet(-3);

        _vm.PushString("releaseownership");
        _vm.PushManagedClosure(ToluaReleaseOwnership);
        _vm.RawSet(-3);

        _vm.PushString("type");
        _vm.PushManagedClosure(ToluaType);
        _vm.RawSet(-3);

        _vm.PushString("cast");
        _vm.PushManagedClosure(ToluaCast);
        _vm.RawSet(-3);

        _vm.PushString("isnull");
        _vm.PushManagedClosure(ToluaIsNull);
        _vm.RawSet(-3);

        _vm.SetGlobal("tolua");
    }

    public ClassBuilder DefineClass(string name, string? baseName = null)
    {
        var desc = new ClassDescriptor(name, baseName);
        _classes[name] = desc;
        return new ClassBuilder(this, desc);
    }

    public void SetGlobalNumber(string name, double value)
    {
        _vm.PushNumber(value);
        _vm.SetGlobal(name);
    }

    public void SetGlobalString(string name, string value)
    {
        _vm.PushString(value);
        _vm.SetGlobal(name);
    }

    private void CommitClass(ClassDescriptor desc)
    {
        // 1. Instance metatable in LUA_REGISTRYINDEX under desc.Name
        _vm.NewMetatable(desc.Name);

        _vm.PushString(".tolua_class");
        _vm.PushString(desc.Name);
        _vm.RawSet(-3);

        // Populate methods on metatable so both Class and Instance lookups find them
        foreach (var kvp in desc.Methods)
        {
            _vm.PushString(kvp.Key);
            _vm.PushManagedClosure(kvp.Value);
            _vm.RawSet(-3);
        }

        foreach (var kvp in desc.NumericConstants)
        {
            _vm.PushString(kvp.Key);
            _vm.PushNumber(kvp.Value);
            _vm.RawSet(-3);
        }

        foreach (var kvp in desc.StringConstants)
        {
            _vm.PushString(kvp.Key);
            _vm.PushString(kvp.Value);
            _vm.RawSet(-3);
        }

        // __index metamethod for instances
        string className = desc.Name;
        _vm.PushString("__index");
        _vm.PushManagedClosure(vm => InstanceIndex(vm, className));
        _vm.RawSet(-3);

        // __newindex metamethod for instances
        _vm.PushString("__newindex");
        _vm.PushManagedClosure(vm => InstanceNewIndex(vm, className));
        _vm.RawSet(-3);

        // __gc metamethod for userdata cleanup
        _vm.PushString("__gc");
        _vm.PushManagedClosure(InstanceGc);
        _vm.RawSet(-3);

        // __eq metamethod comparing unboxed handles
        _vm.PushString("__eq");
        _vm.PushManagedClosure(InstanceEq);
        _vm.RawSet(-3);

        // Link base class metatable as metatable of this metatable if inherited
        if (!string.IsNullOrEmpty(desc.BaseName) && _classes.ContainsKey(desc.BaseName))
        {
            _vm.GetMetatableByName(desc.BaseName);
            _vm.SetMetatable(-2);
        }

        _vm.Pop(1); // Pop metatable

        // 2. Global class table (used for Class:New(...), Class:GetSingleton(), etc.)
        _vm.NewTable();
        foreach (var kvp in desc.Methods)
        {
            _vm.PushString(kvp.Key);
            _vm.PushManagedClosure(kvp.Value);
            _vm.RawSet(-3);
        }

        foreach (var kvp in desc.NumericConstants)
        {
            _vm.PushString(kvp.Key);
            _vm.PushNumber(kvp.Value);
            _vm.RawSet(-3);
        }

        foreach (var kvp in desc.StringConstants)
        {
            _vm.PushString(kvp.Key);
            _vm.PushString(kvp.Value);
            _vm.RawSet(-3);
        }

        // Class table metatable forwards missing members to BaseName class table if inherited
        if (!string.IsNullOrEmpty(desc.BaseName))
        {
            _vm.NewTable();
            _vm.PushString("__index");
            _vm.GetGlobal(desc.BaseName);
            _vm.RawSet(-3);
            _vm.SetMetatable(-2);
        }

        _vm.SetGlobal(desc.Name);
    }

    public void PushObject(object? instance, string className)
    {
        if (instance == null)
        {
            _vm.PushNil();
            return;
        }

        if (!_objectToHandle.TryGetValue(instance, out nint handle))
        {
            handle = _nextHandle++;
            _objectToHandle[instance] = handle;
            _handleToObject[handle] = instance;
            _handleClassNames[handle] = className;
        }

        // Lookup in ubox first so identical C# references share the exact Lua userdata
        _vm.PushString(UboxRegistryKey);
        _vm.RawGet(LuaNative.LUA_REGISTRYINDEX); // stack: [ubox]
        _vm.PushLightUserdata((IntPtr)handle);
        _vm.RawGet(-2); // stack: [ubox, existing_or_nil]

        if (_vm.IsUserdata(-1))
        {
            _vm.Remove(-2); // remove ubox, leave userdata on top
            return;
        }

        _vm.Pop(1); // pop nil

        _vm.BoxPointer((IntPtr)handle); // stack: [ubox, userdata]
        _vm.GetMetatableByName(className);
        if (!_vm.IsTable(-1))
        {
            _vm.Pop(1);
            throw new InvalidOperationException($"tolua++ class '{className}' is not registered.");
        }
        _vm.SetMetatable(-2);

        // Store ubox[handle] = userdata
        _vm.PushLightUserdata((IntPtr)handle);
        _vm.PushValue(-2);
        _vm.RawSet(-4);

        _vm.Remove(-2); // remove ubox, leave userdata on top
    }

    public T CheckObject<T>(int stackIndex, string expectedClass) where T : class
    {
        object? obj = TryGetObject(stackIndex);
        if (obj is T typed)
            return typed;

        throw new LuaScriptException($"Expected '{expectedClass}' at argument #{stackIndex}, got {_vm.TypeName(_vm.Type(stackIndex))}.");
    }

    public T? OptObject<T>(int stackIndex, string expectedClass) where T : class
    {
        if (_vm.IsNoneOrNil(stackIndex))
            return null;
        return CheckObject<T>(stackIndex, expectedClass);
    }

    public object? TryGetObject(int stackIndex)
    {
        if (!_vm.IsUserdata(stackIndex) || _vm.IsLightUserdata(stackIndex))
            return null;

        nint handle = _vm.UnboxPointer(stackIndex);
        if (handle == 0)
            return null;

        return _handleToObject.TryGetValue(handle, out object? obj) ? obj : null;
    }

    private ClassDescriptor? FindClass(string name) => _classes.TryGetValue(name, out var d) ? d : null;

    private bool IsSubclassOf(string derivedName, string targetBaseName)
    {
        string? cur = derivedName;
        while (!string.IsNullOrEmpty(cur))
        {
            if (cur == targetBaseName) return true;
            cur = _classes.TryGetValue(cur, out var d) ? d.BaseName : null;
        }
        return false;
    }

    private int InstanceIndex(LuaVm vm, string className)
    {
        // Args: (1=userdata, 2=key)
        string? key = vm.ToStringValue(2);
        if (key == null)
        {
            vm.PushNil();
            return 1;
        }

        // 1. Check peer table if present
        vm.PushString(PeersRegistryKey);
        vm.RawGet(LuaNative.LUA_REGISTRYINDEX);
        vm.PushValue(1);
        vm.RawGet(-2);
        if (vm.IsTable(-1))
        {
            vm.PushValue(2);
            vm.RawGet(-2);
            if (!vm.IsNil(-1))
            {
                vm.Remove(-2); // peer table
                vm.Remove(-2); // peers registry
                return 1;
            }
            vm.Pop(1);
        }
        vm.Pop(2); // peer table/nil + peers registry

        // 2. Walk class hierarchy for property getters or methods/constants
        object? instance = TryGetObject(1);
        string? cur = className;
        while (!string.IsNullOrEmpty(cur))
        {
            if (_classes.TryGetValue(cur, out var desc))
            {
                if (instance != null && desc.PropertyGetters.TryGetValue(key, out var getter))
                    return getter(vm, instance);

                vm.GetMetatableByName(cur);
                vm.PushValue(2);
                vm.RawGet(-2);
                if (!vm.IsNil(-1))
                {
                    vm.Remove(-2);
                    return 1;
                }
                vm.Pop(2);
                cur = desc.BaseName;
            }
            else
            {
                break;
            }
        }

        vm.PushNil();
        return 1;
    }

    private int InstanceNewIndex(LuaVm vm, string className)
    {
        // Args: (1=userdata, 2=key, 3=value)
        string? key = vm.ToStringValue(2);
        object? instance = TryGetObject(1);
        if (key != null && instance != null)
        {
            string? cur = className;
            while (!string.IsNullOrEmpty(cur))
            {
                if (_classes.TryGetValue(cur, out var desc))
                {
                    if (desc.PropertySetters.TryGetValue(key, out var setter))
                    {
                        setter(vm, instance, 3);
                        return 0;
                    }
                    cur = desc.BaseName;
                }
                else
                {
                    break;
                }
            }
        }

        // Store in peer table
        vm.PushString(PeersRegistryKey);
        vm.RawGet(LuaNative.LUA_REGISTRYINDEX);
        vm.PushValue(1);
        vm.RawGet(-2);
        if (!vm.IsTable(-1))
        {
            vm.Pop(1);
            vm.NewTable();
            vm.PushValue(1);
            vm.PushValue(-2);
            vm.RawSet(-4);
        }
        vm.PushValue(2);
        vm.PushValue(3);
        vm.RawSet(-3);
        vm.Pop(2);
        return 0;
    }

    private int InstanceGc(LuaVm vm)
    {
        if (vm.IsUserdata(1) && !vm.IsLightUserdata(1))
        {
            nint handle = vm.UnboxPointer(1);
            if (handle != 0)
            {
                _luaOwnedHandles.Remove(handle);
                // Keep C# object alive if referenced elsewhere in GameFlowModel/ScoreKeeperModel,
                // only clear handle mapping when unowned or let managed GC handle the C# model.
                if (_handleToObject.TryGetValue(handle, out object? obj))
                {
                    _handleToObject.Remove(handle);
                    _objectToHandle.Remove(obj);
                    _handleClassNames.Remove(handle);
                }
                LuaNative.tsg_lua_setboxpointer(vm.RawState, 1, IntPtr.Zero);
            }
        }
        return 0;
    }

    private int InstanceEq(LuaVm vm)
    {
        object? a = TryGetObject(1);
        object? b = TryGetObject(2);
        vm.PushBoolean(ReferenceEquals(a, b) && a != null);
        return 1;
    }

    private int ToluaTakeOwnership(LuaVm vm)
    {
        if (!vm.IsUserdata(1) || vm.IsLightUserdata(1))
        {
            vm.PushBoolean(false);
            return 1;
        }

        nint handle = vm.UnboxPointer(1);
        if (handle == 0 || !_handleToObject.ContainsKey(handle))
        {
            vm.PushBoolean(false);
            return 1;
        }

        _luaOwnedHandles.Add(handle);
        vm.PushBoolean(true);
        return 1;
    }

    private int ToluaReleaseOwnership(LuaVm vm)
    {
        if (!vm.IsUserdata(1) || vm.IsLightUserdata(1))
        {
            vm.PushBoolean(false);
            return 1;
        }

        nint handle = vm.UnboxPointer(1);
        bool removed = _luaOwnedHandles.Remove(handle);
        vm.PushBoolean(removed || _handleToObject.ContainsKey(handle));
        return 1;
    }

    private int ToluaType(LuaVm vm)
    {
        if (vm.IsUserdata(1) && !vm.IsLightUserdata(1))
        {
            nint handle = vm.UnboxPointer(1);
            if (handle != 0 && _handleClassNames.TryGetValue(handle, out string? clsName))
            {
                vm.PushString(clsName);
                return 1;
            }
        }

        vm.PushString(vm.TypeName(vm.Type(1)));
        return 1;
    }

    private int ToluaCast(LuaVm vm)
    {
        object? obj = TryGetObject(1);
        string targetType = vm.CheckString(2);
        if (obj == null)
        {
            vm.PushNil();
            return 1;
        }

        nint handle = vm.UnboxPointer(1);
        if (_handleClassNames.TryGetValue(handle, out string? currentClass) && IsSubclassOf(currentClass, targetType))
        {
            vm.PushValue(1);
            return 1;
        }

        PushObject(obj, targetType);
        return 1;
    }

    private int ToluaIsNull(LuaVm vm)
    {
        if (vm.IsNoneOrNil(1))
        {
            vm.PushBoolean(true);
            return 1;
        }
        if (vm.IsUserdata(1) && !vm.IsLightUserdata(1))
        {
            vm.PushBoolean(_vm.UnboxPointer(1) == 0);
            return 1;
        }
        vm.PushBoolean(false);
        return 1;
    }
}
