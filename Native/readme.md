Simply copy the lua-5.0.2 'src' folder into `Native/lua-5.0.2/`
and the 'include' folder into `Native/lua-5.0.2/include/`:
    Native\lua-5.0.2\include\lauxlib.h
    Native\lua-5.0.2\include\lua.h
    Native\lua-5.0.2\include\lualib.h

layout should be:
    Directory: boot\Native\lua-5.0.2
        include/
        src/
        COPYRIGHT
        README
        tsg_lua_shim.c

then execute the build_lua502.ps1 script to generate the lua502.dll

