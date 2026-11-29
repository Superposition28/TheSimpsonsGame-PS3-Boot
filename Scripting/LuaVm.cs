using System.Runtime.InteropServices;
using System.Text;

namespace TheSimpsonsGame.Boot.Scripting;

public sealed class LuaScriptException : Exception
{
    public LuaScriptException(string message) : base(message) { }
    public LuaScriptException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>
/// Safe managed wrapper over a native Lua 5.0.2 <c>lua_State*</c>.
/// Handles callback trampolining without unwinding <c>longjmp</c> across CLR frames.
/// </summary>
public sealed class LuaVm : IDisposable
{
    private IntPtr _state;
    private readonly GCHandle _callbackPin;
    private readonly LuaNative.ManagedLuaCallback _dispatcher;
    private readonly List<Func<LuaVm, int>> _callbacks = new();
    private bool _disposed;

    public IntPtr RawState => _state;
    public double FloatMax { get; }

    public LuaVm()
    {
        _state = LuaNative.tsg_lua_open_with_libs();
        if (_state == IntPtr.Zero)
            throw new InvalidOperationException("Failed to initialize Lua 5.0.2 VM (lua_open returned NULL).");

        FloatMax = LuaNative.tsg_lua_flt_max();
        _dispatcher = DispatchCallback;
        _callbackPin = GCHandle.Alloc(_dispatcher);
        LuaNative.tsg_lua_set_managed_dispatcher(_state, Marshal.GetFunctionPointerForDelegate(_dispatcher), IntPtr.Zero);
    }

    private int DispatchCallback(IntPtr state, int callbackId, IntPtr context)
    {
        if (_disposed || callbackId < 0 || callbackId >= _callbacks.Count)
        {
            LuaNative.lua_pushstring(state, $"Invalid managed Lua callback ID {callbackId}");
            return -1;
        }

        try
        {
            return _callbacks[callbackId](this);
        }
        catch (LuaScriptException ex)
        {
            LuaNative.lua_pushstring(state, ex.Message);
            return -1;
        }
        catch (Exception ex)
        {
            LuaNative.lua_pushstring(state, $"Host exception: {ex.Message}");
            return -1;
        }
    }

    public int RegisterCallback(Func<LuaVm, int> handler)
    {
        int id = _callbacks.Count;
        _callbacks.Add(handler);
        return id;
    }

    public void PushManagedClosure(Func<LuaVm, int> handler)
    {
        int id = RegisterCallback(handler);
        LuaNative.tsg_lua_push_managed_closure(_state, id);
    }

    public void RegisterGlobalFunction(string name, Func<LuaVm, int> handler)
    {
        PushManagedClosure(handler);
        SetGlobal(name);
    }

    public int GetTop() => LuaNative.lua_gettop(_state);
    public void SetTop(int idx) => LuaNative.lua_settop(_state, idx);
    public void Pop(int count = 1) => LuaNative.tsg_lua_pop(_state, count);
    public void PushValue(int idx) => LuaNative.lua_pushvalue(_state, idx);
    public void Remove(int idx) => LuaNative.lua_remove(_state, idx);
    public void Insert(int idx) => LuaNative.lua_insert(_state, idx);
    public void Replace(int idx) => LuaNative.lua_replace(_state, idx);
    public bool CheckStack(int extra) => LuaNative.lua_checkstack(_state, extra) != 0;

    public int Type(int idx) => LuaNative.lua_type(_state, idx);
    public string TypeName(int typeCode) => Marshal.PtrToStringUTF8(LuaNative.lua_typename(_state, typeCode)) ?? "unknown";
    public bool IsNil(int idx) => LuaNative.tsg_lua_isnil(_state, idx) != 0;
    public bool IsNoneOrNil(int idx) => LuaNative.tsg_lua_isnoneornil(_state, idx) != 0;
    public bool IsBoolean(int idx) => LuaNative.tsg_lua_isboolean(_state, idx) != 0;
    public bool IsNumber(int idx) => LuaNative.lua_isnumber(_state, idx) != 0;
    public bool IsString(int idx) => LuaNative.lua_isstring(_state, idx) != 0;
    public bool IsTable(int idx) => LuaNative.tsg_lua_istable(_state, idx) != 0;
    public bool IsFunction(int idx) => LuaNative.tsg_lua_isfunction(_state, idx) != 0;
    public bool IsUserdata(int idx) => LuaNative.lua_isuserdata(_state, idx) != 0;
    public bool IsLightUserdata(int idx) => LuaNative.tsg_lua_islightuserdata(_state, idx) != 0;

    public double ToNumber(int idx) => LuaNative.lua_tonumber(_state, idx);
    public int ToInt(int idx) => (int)LuaNative.lua_tonumber(_state, idx);
    public bool ToBoolean(int idx) => LuaNative.lua_toboolean(_state, idx) != 0;

    public string? ToStringValue(int idx)
    {
        if (IsNoneOrNil(idx)) return null;
        IntPtr ptr = LuaNative.lua_tostring(_state, idx);
        if (ptr == IntPtr.Zero) return null;
        int len = (int)LuaNative.lua_strlen(_state, idx);
        if (len <= 0) return string.Empty;
        byte[] bytes = new byte[len];
        Marshal.Copy(ptr, bytes, 0, len);
        return Encoding.Latin1.GetString(bytes);
    }

    public string CheckString(int idx)
    {
        if (Type(idx) != LuaNative.LUA_TSTRING && Type(idx) != LuaNative.LUA_TNUMBER)
            throw new LuaScriptException($"Expected string at argument #{idx}, got {TypeName(Type(idx))}.");
        return ToStringValue(idx) ?? string.Empty;
    }

    public string? OptString(int idx, string? defaultValue = null)
    {
        if (IsNoneOrNil(idx)) return defaultValue;
        return CheckString(idx);
    }

    public double CheckNumber(int idx)
    {
        if (!IsNumber(idx))
            throw new LuaScriptException($"Expected number at argument #{idx}, got {TypeName(Type(idx))}.");
        return ToNumber(idx);
    }

    public int CheckInt(int idx) => (int)CheckNumber(idx);
    public double OptNumber(int idx, double defaultValue) => IsNoneOrNil(idx) ? defaultValue : CheckNumber(idx);
    public int OptInt(int idx, int defaultValue) => IsNoneOrNil(idx) ? defaultValue : CheckInt(idx);
    public bool OptBoolean(int idx, bool defaultValue) => IsNoneOrNil(idx) ? defaultValue : ToBoolean(idx);

    public IntPtr ToUserdata(int idx) => LuaNative.lua_touserdata(_state, idx);
    public IntPtr UnboxPointer(int idx) => LuaNative.tsg_lua_unboxpointer(_state, idx);

    public void PushNil() => LuaNative.lua_pushnil(_state);
    public void PushNumber(double value) => LuaNative.lua_pushnumber(_state, (float)value);
    public void PushBoolean(bool value) => LuaNative.lua_pushboolean(_state, value ? 1 : 0);
    public void PushLightUserdata(IntPtr ptr) => LuaNative.lua_pushlightuserdata(_state, ptr);
    public void BoxPointer(IntPtr ptr) => LuaNative.tsg_lua_boxpointer(_state, ptr);

    public void PushString(string? value)
    {
        if (value == null)
        {
            PushNil();
            return;
        }
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        LuaNative.lua_pushlstring(_state, bytes, (nuint)bytes.Length);
    }

    public void NewTable() => LuaNative.lua_newtable(_state);
    public void GetTable(int idx) => LuaNative.lua_gettable(_state, idx);
    public void SetTable(int idx) => LuaNative.lua_settable(_state, idx);
    public void RawGet(int idx) => LuaNative.lua_rawget(_state, idx);
    public void RawSet(int idx) => LuaNative.lua_rawset(_state, idx);
    public void RawGetI(int idx, int n) => LuaNative.lua_rawgeti(_state, idx, n);
    public void RawSetI(int idx, int n) => LuaNative.lua_rawseti(_state, idx, n);
    public bool GetMetatable(int idx) => LuaNative.lua_getmetatable(_state, idx) != 0;
    public void SetMetatable(int idx) => LuaNative.lua_setmetatable(_state, idx);
    public void GetGlobal(string name) => LuaNative.tsg_lua_getglobal(_state, name);
    public void SetGlobal(string name) => LuaNative.tsg_lua_setglobal(_state, name);
    public void GetRegistry() => LuaNative.tsg_lua_getregistry(_state);
    public bool NewMetatable(string name) => LuaNative.luaL_newmetatable(_state, name) != 0;
    public void GetMetatableByName(string name) => LuaNative.luaL_getmetatable(_state, name);
    public int GetTableN(int idx) => LuaNative.luaL_getn(_state, idx);
    public bool Next(int idx) => LuaNative.lua_next(_state, idx) != 0;

    public int RaiseError(string message)
    {
        PushString(message);
        return -1;
    }

    public void ExecuteBuffer(byte[] scriptBytes, string chunkName)
    {
        int rc = LuaNative.tsg_lua_dobuffer(_state, scriptBytes, (nuint)scriptBytes.Length, chunkName);
        if (rc != 0)
        {
            string err = ToStringValue(-1) ?? $"Lua error code {rc}";
            Pop(1);
            throw new LuaScriptException($"Lua chunk '{chunkName}' failed: {err}");
        }
    }

    public void ExecuteString(string script, string chunkName = "chunk")
    {
        byte[] bytes = Encoding.Latin1.GetBytes(script);
        ExecuteBuffer(bytes, chunkName);
    }

    public void ExecuteFile(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Lua script not found: {filePath}", filePath);

        byte[] bytes = File.ReadAllBytes(filePath);
        ExecuteBuffer(bytes, $"@{filePath}");
    }

    public int CallGlobalIfExists(string functionName, int nresults = 0)
    {
        int top = GetTop();
        GetGlobal(functionName);
        if (!IsFunction(-1))
        {
            SetTop(top);
            return 0;
        }

        int rc = LuaNative.lua_pcall(_state, 0, nresults, 0);
        if (rc != 0)
        {
            string err = ToStringValue(-1) ?? $"Lua error code {rc}";
            SetTop(top);
            throw new LuaScriptException($"Lua call '{functionName}()' failed: {err}");
        }

        return GetTop() - top;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_state != IntPtr.Zero)
        {
            LuaNative.lua_close(_state);
            _state = IntPtr.Zero;
        }

        if (_callbackPin.IsAllocated)
        {
            _callbackPin.Free();
        }
    }
}
