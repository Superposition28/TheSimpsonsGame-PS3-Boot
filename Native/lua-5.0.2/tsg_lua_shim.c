/*
 * tsg_lua_shim.c - Clean C interop shim over official MIT Lua 5.0.2 for tsgboot (.NET 10 P/Invoke)
 *
 * Keeps macro-based Lua 5.0.2 API operations, standard library initialization, and
 * longjmp-based lua_error() transitions strictly inside native C frames.
 */

#include <float.h>
#include <stddef.h>
#include <string.h>

#include "lua.h"
#include "lauxlib.h"
#include "lualib.h"

#ifdef _WIN32
#define TSG_EXPORT __declspec(dllexport)
#else
#define TSG_EXPORT
#endif

typedef int (*tsg_managed_lua_cb)(lua_State *L, int callback_id, void *context);

static const char TSG_DISPATCH_CB_KEY = 0;
static const char TSG_DISPATCH_CTX_KEY = 0;

TSG_EXPORT lua_State *tsg_lua_open_with_libs(void)
{
    lua_State *L = lua_open();
    if (!L)
    {
        return NULL;
    }

    luaopen_base(L);
    lua_settop(L, 0);
    luaopen_table(L);
    lua_settop(L, 0);
    luaopen_string(L);
    lua_settop(L, 0);
    luaopen_math(L);
    lua_settop(L, 0);
    return L;
}

TSG_EXPORT void tsg_lua_set_managed_dispatcher(lua_State *L, tsg_managed_lua_cb cb, void *context)
{
    lua_pushlightuserdata(L, (void *)&TSG_DISPATCH_CB_KEY);
    lua_pushlightuserdata(L, (void *)cb);
    lua_rawset(L, LUA_REGISTRYINDEX);

    lua_pushlightuserdata(L, (void *)&TSG_DISPATCH_CTX_KEY);
    lua_pushlightuserdata(L, context);
    lua_rawset(L, LUA_REGISTRYINDEX);
}

static int tsg_lua_managed_trampoline(lua_State *L)
{
    int callback_id = (int)lua_tonumber(L, lua_upvalueindex(1));

    lua_pushlightuserdata(L, (void *)&TSG_DISPATCH_CB_KEY);
    lua_rawget(L, LUA_REGISTRYINDEX);
    tsg_managed_lua_cb cb = (tsg_managed_lua_cb)lua_touserdata(L, -1);
    lua_pop(L, 1);

    lua_pushlightuserdata(L, (void *)&TSG_DISPATCH_CTX_KEY);
    lua_rawget(L, LUA_REGISTRYINDEX);
    void *ctx = lua_touserdata(L, -1);
    lua_pop(L, 1);

    if (!cb)
    {
        lua_pushstring(L, "tsgboot native dispatcher is not initialized");
        return lua_error(L);
    }

    int rc = cb(L, callback_id, ctx);
    if (rc < 0)
    {
        /* Managed handler pushed an error message on top of stack and returned < 0. */
        return lua_error(L);
    }
    return rc;
}

TSG_EXPORT void tsg_lua_push_managed_closure(lua_State *L, int callback_id)
{
    lua_pushnumber(L, (lua_Number)callback_id);
    lua_pushcclosure(L, tsg_lua_managed_trampoline, 1);
}

TSG_EXPORT void tsg_lua_pop(lua_State *L, int n)
{
    lua_pop(L, n);
}

TSG_EXPORT void tsg_lua_getglobal(lua_State *L, const char *name)
{
    lua_getglobal(L, name);
}

TSG_EXPORT void tsg_lua_setglobal(lua_State *L, const char *name)
{
    lua_setglobal(L, name);
}

TSG_EXPORT void tsg_lua_getregistry(lua_State *L)
{
    lua_getregistry(L);
}

TSG_EXPORT int tsg_lua_upvalueindex(int i)
{
    return lua_upvalueindex(i);
}

TSG_EXPORT void tsg_lua_boxpointer(lua_State *L, void *u)
{
    lua_boxpointer(L, u);
}

TSG_EXPORT void *tsg_lua_unboxpointer(lua_State *L, int idx)
{
    return lua_unboxpointer(L, idx);
}

TSG_EXPORT void tsg_lua_setboxpointer(lua_State *L, int idx, void *u)
{
    void **ud = (void **)lua_touserdata(L, idx);
    if (ud)
    {
        *ud = u;
    }
}

TSG_EXPORT int tsg_lua_isnil(lua_State *L, int idx) { return lua_isnil(L, idx); }
TSG_EXPORT int tsg_lua_istable(lua_State *L, int idx) { return lua_istable(L, idx); }
TSG_EXPORT int tsg_lua_isfunction(lua_State *L, int idx) { return lua_isfunction(L, idx); }
TSG_EXPORT int tsg_lua_isboolean(lua_State *L, int idx) { return lua_isboolean(L, idx); }
TSG_EXPORT int tsg_lua_isnoneornil(lua_State *L, int idx) { return lua_isnoneornil(L, idx); }
TSG_EXPORT int tsg_lua_islightuserdata(lua_State *L, int idx) { return lua_islightuserdata(L, idx); }

TSG_EXPORT int tsg_lua_dobuffer(lua_State *L, const char *buff, size_t sz, const char *name)
{
    int status = luaL_loadbuffer(L, buff, sz, name);
    if (status != 0)
    {
        return status;
    }
    return lua_pcall(L, 0, LUA_MULTRET, 0);
}

TSG_EXPORT int tsg_lua_dofile_safe(lua_State *L, const char *filename)
{
    int status = luaL_loadfile(L, filename);
    if (status != 0)
    {
        return status;
    }
    return lua_pcall(L, 0, LUA_MULTRET, 0);
}

TSG_EXPORT double tsg_lua_flt_max(void)
{
    return (double)FLT_MAX;
}
