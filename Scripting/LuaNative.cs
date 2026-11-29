using System.Reflection;
using System.Runtime.InteropServices;

namespace TheSimpsonsGame.Boot.Scripting;

/// <summary>
/// P/Invoke bindings to the vendored official Lua 5.0.2 C core (<c>lua502.dll</c>)
/// and its <c>tsg_lua_shim.c</c> interop helpers.
/// </summary>
internal static class LuaNative
{
    public const string DllName = "lua502";

    public const int LUA_MULTRET = -1;
    public const int LUA_REGISTRYINDEX = -10000;
    public const int LUA_GLOBALSINDEX = -10001;

    public const int LUA_TNONE = -1;
    public const int LUA_TNIL = 0;
    public const int LUA_TBOOLEAN = 1;
    public const int LUA_TLIGHTUSERDATA = 2;
    public const int LUA_TNUMBER = 3;
    public const int LUA_TSTRING = 4;
    public const int LUA_TTABLE = 5;
    public const int LUA_TFUNCTION = 6;
    public const int LUA_TUSERDATA = 7;
    public const int LUA_TTHREAD = 8;

    public const int LUA_ERRRUN = 1;
    public const int LUA_ERRFILE = 2;
    public const int LUA_ERRSYNTAX = 3;
    public const int LUA_ERRMEM = 4;
    public const int LUA_ERRERR = 5;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int ManagedLuaCallback(IntPtr L, int callbackId, IntPtr context);

    static LuaNative()
    {
        NativeLibrary.SetDllImportResolver(typeof(LuaNative).Assembly, ResolveLibrary);
    }

    private static IntPtr ResolveLibrary(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!string.Equals(libraryName, DllName, StringComparison.OrdinalIgnoreCase))
            return IntPtr.Zero;

        string[] candidates =
        [
            Path.Combine(AppContext.BaseDirectory, "lua502.dll"),
            Path.Combine(AppContext.BaseDirectory, "Native", "lua502.dll"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Native", "lua502.dll"))
        ];

        foreach (string path in candidates)
        {
            if (File.Exists(path) && NativeLibrary.TryLoad(path, out IntPtr handle))
                return handle;
        }

        return IntPtr.Zero;
    }

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr tsg_lua_open_with_libs();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_close(IntPtr L);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void tsg_lua_set_managed_dispatcher(IntPtr L, IntPtr cb, IntPtr context);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void tsg_lua_push_managed_closure(IntPtr L, int callbackId);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int lua_gettop(IntPtr L);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_settop(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_pushvalue(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_remove(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_insert(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_replace(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int lua_checkstack(IntPtr L, int sz);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int lua_isnumber(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int lua_isstring(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int lua_iscfunction(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int lua_isuserdata(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int lua_type(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr lua_typename(IntPtr L, int tp);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int lua_equal(IntPtr L, int idx1, int idx2);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int lua_rawequal(IntPtr L, int idx1, int idx2);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern float lua_tonumber(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int lua_toboolean(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr lua_tostring(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern nuint lua_strlen(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr lua_touserdata(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_pushnil(IntPtr L);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_pushnumber(IntPtr L, float n);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_pushlstring(IntPtr L, byte[] s, nuint len);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_pushstring(IntPtr L, [MarshalAs(UnmanagedType.LPUTF8Str)] string s);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_pushboolean(IntPtr L, int b);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_pushlightuserdata(IntPtr L, IntPtr p);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_gettable(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_rawget(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_rawgeti(IntPtr L, int idx, int n);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_newtable(IntPtr L);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr lua_newuserdata(IntPtr L, nuint sz);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int lua_getmetatable(IntPtr L, int objindex);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_settable(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_rawset(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void lua_rawseti(IntPtr L, int idx, int n);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int lua_setmetatable(IntPtr L, int objindex);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int lua_pcall(IntPtr L, int nargs, int nresults, int errfunc);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int lua_next(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int luaL_newmetatable(IntPtr L, [MarshalAs(UnmanagedType.LPUTF8Str)] string tname);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void luaL_getmetatable(IntPtr L, [MarshalAs(UnmanagedType.LPUTF8Str)] string tname);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int luaL_getn(IntPtr L, int t);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void tsg_lua_pop(IntPtr L, int n);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void tsg_lua_getglobal(IntPtr L, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void tsg_lua_setglobal(IntPtr L, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void tsg_lua_getregistry(IntPtr L);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void tsg_lua_boxpointer(IntPtr L, IntPtr u);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr tsg_lua_unboxpointer(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void tsg_lua_setboxpointer(IntPtr L, int idx, IntPtr u);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int tsg_lua_isnil(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int tsg_lua_istable(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int tsg_lua_isfunction(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int tsg_lua_isboolean(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int tsg_lua_isnoneornil(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int tsg_lua_islightuserdata(IntPtr L, int idx);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int tsg_lua_dobuffer(IntPtr L, byte[] buff, nuint sz, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int tsg_lua_dofile_safe(IntPtr L, [MarshalAs(UnmanagedType.LPUTF8Str)] string filename);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern double tsg_lua_flt_max();
}
