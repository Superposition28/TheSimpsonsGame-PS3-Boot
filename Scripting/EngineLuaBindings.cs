using System.Globalization;

namespace TheSimpsonsGame.Boot.Scripting;

public sealed record DispatchedLuaMessage(string MessageName, string? DataType, object? Data);

/// <summary>
/// Registers custom EBOOT LuaVM globals and types verified in <c>080_lua_bindings_catalog.json</c>:
/// <c>print</c>, <c>SendMessage</c>, <c>FindVariable</c>/<c>Variable</c>, <c>UInt32</c>, <c>Int32</c>,
/// <c>MessageReceiverNew</c>/<c>MessageReceiver</c>, and the verbatim embedded Lua chunk at <c>0x1018FC68</c>.
/// </summary>
internal static class EngineLuaBindings
{
    private const string EmbeddedMessageReceiverChunk = """

MessageReceiverRegistry = { n = 1 }
MessageReceiverMeta =
{
__index =
function( self, key )
local v = rawget( self, key )
if v == nil then
return getmetatable(self)[key]
else
return v
end
end,
AddMessage = function( self, strMessageName, strDataTypeName ) self.m_pReceiver:AddMessage( strMessageName, strDataTypeName ) end,
RemoveMessage = function( self, strMessageName ) self.m_pReceiver:RemoveMessage( strMessageName ) end,
RemoveAllMessages = function( self ) self.m_pReceiver:RemoveAllMessages() end,
Delete = function( self ) self:RemoveAllMessages() self.m_pReceiver = nil MessageReceiverRegistry[self.m_handle] = nil return nil end
}
function MessageReceiverReceive( handle, strMessageName, strDataTypeName, pData )
local obj = MessageReceiverRegistry[handle]
assert( obj )
obj:m_receiveFunction( strMessageName, strDataTypeName, pData )
end
function NewMessageReceiver( receiveFunction )
local newObj = {}
local newHandle = MessageReceiverRegistry.n + 1
MessageReceiverRegistry.n = newHandle
MessageReceiverRegistry[newHandle] = newObj
newObj.m_handle = newHandle
newObj.m_pReceiver = MessageReceiverNew( newHandle )
newObj.m_receiveFunction = receiveFunction
setmetatable( newObj, MessageReceiverMeta )
return newObj
end  
""";

    public sealed class EngineVariable
    {
        public required string Name { get; init; }
        public double Value { get; set; }
    }

    public sealed class BoxedUInt32
    {
        public uint Value { get; set; }
    }

    public sealed class BoxedInt32
    {
        public int Value { get; set; }
    }

    public sealed class MessageReceiverBinding
    {
        public int Handle { get; init; }
        public List<(string MessageName, string? DataType)> Subscriptions { get; } = new();
    }

    public sealed class EngineLuaState
    {
        public List<string> PrintLines { get; } = new();
        public List<DispatchedLuaMessage> SentMessages { get; } = new();
        public Dictionary<string, EngineVariable> Variables { get; } = new(StringComparer.Ordinal);
        public Dictionary<int, MessageReceiverBinding> Receivers { get; } = new();
        public bool EchoPrintToConsole { get; set; }
    }

    public static void Register(ToluaRuntime tolua, EngineLuaState state)
    {
        LuaVm vm = tolua.Vm;

        // Global PI registered by math extension (0x0048fd84)
        tolua.SetGlobalNumber("PI", 3.1415927f);

        // 1. print(...) override (0x0048FA78)
        vm.RegisterGlobalFunction("print", v =>
        {
            int n = v.GetTop();
            var parts = new string[n];
            for (int i = 1; i <= n; i++)
            {
                parts[i - 1] = FormatLuaValue(v, i);
            }
            string line = string.Join("\t", parts);
            state.PrintLines.Add(line);
            if (state.EchoPrintToConsole)
            {
                Console.WriteLine($"[Lua] {line}");
            }
            return 0;
        });

        // 2. SendMessage(msgName, dataType = nil, data = nil) (0x004F4974)
        vm.RegisterGlobalFunction("SendMessage", v =>
        {
            string msgName = v.CheckString(1);
            string? dataType = v.OptString(2);
            object? data = null;
            if (!v.IsNoneOrNil(3))
            {
                data = v.Type(3) switch
                {
                    LuaNative.LUA_TNUMBER => v.ToNumber(3),
                    LuaNative.LUA_TSTRING => v.ToStringValue(3),
                    LuaNative.LUA_TUSERDATA => tolua.TryGetObject(3) ?? v.ToUserdata(3),
                    LuaNative.LUA_TLIGHTUSERDATA => v.ToUserdata(3),
                    LuaNative.LUA_TBOOLEAN => v.ToBoolean(3),
                    _ => null
                };
            }
            state.SentMessages.Add(new DispatchedLuaMessage(msgName, dataType, data));
            return 0;
        });

        // 3. Variable + FindVariable(varName) (0x00490330 / 0x004904C0)
        tolua.DefineClass("Variable")
            .AddMethod("Get", v =>
            {
                var variable = tolua.CheckObject<EngineVariable>(1, "Variable");
                v.PushNumber(variable.Value);
                return 1;
            })
            .AddMethod("Set", v =>
            {
                var variable = tolua.CheckObject<EngineVariable>(1, "Variable");
                variable.Value = v.CheckNumber(2);
                return 0;
            })
            .AddMethod("__tostring", v =>
            {
                var variable = tolua.CheckObject<EngineVariable>(1, "Variable");
                v.PushString($"{variable.Name}={variable.Value.ToString(CultureInfo.InvariantCulture)}");
                return 1;
            })
            .Commit();

        vm.RegisterGlobalFunction("FindVariable", v =>
        {
            string varName = v.CheckString(1);
            if (!state.Variables.TryGetValue(varName, out var variable))
            {
                variable = new EngineVariable { Name = varName, Value = 0 };
                state.Variables[varName] = variable;
            }
            tolua.PushObject(variable, "Variable");
            return 1;
        });

        // 4. UInt32 + Int32 boxed 32-bit integer userdata types (0x004F3A68)
        RegisterNumericBoxTypes(tolua);

        // 5. MessageReceiver + MessageReceiverNew (0x0048B454 / 0x0048C230)
        tolua.DefineClass("MessageReceiver")
            .AddMethod("AddMessage", v =>
            {
                var rx = tolua.CheckObject<MessageReceiverBinding>(1, "MessageReceiver");
                string msgName = v.CheckString(2);
                string? dataType = v.OptString(3);
                rx.Subscriptions.Add((msgName, dataType));
                return 0;
            })
            .AddMethod("Remove", v =>
            {
                var rx = tolua.CheckObject<MessageReceiverBinding>(1, "MessageReceiver");
                string msgName = v.CheckString(2);
                rx.Subscriptions.RemoveAll(s => string.Equals(s.MessageName, msgName, StringComparison.Ordinal));
                return 0;
            })
            .AddMethod("RemoveMessage", v =>
            {
                var rx = tolua.CheckObject<MessageReceiverBinding>(1, "MessageReceiver");
                string msgName = v.CheckString(2);
                rx.Subscriptions.RemoveAll(s => string.Equals(s.MessageName, msgName, StringComparison.Ordinal));
                return 0;
            })
            .AddMethod("RemoveAllMessages", v =>
            {
                var rx = tolua.CheckObject<MessageReceiverBinding>(1, "MessageReceiver");
                rx.Subscriptions.Clear();
                return 0;
            })
            .Commit();

        vm.RegisterGlobalFunction("MessageReceiverNew", v =>
        {
            int handle = v.CheckInt(1);
            var rx = new MessageReceiverBinding { Handle = handle };
            state.Receivers[handle] = rx;
            tolua.PushObject(rx, "MessageReceiver");
            return 1;
        });

        // 6. Execute verbatim embedded Lua chunk (0x1018FC68 via 0x0048B294)
        vm.ExecuteString(EmbeddedMessageReceiverChunk, "tolua: embedded Lua code");
    }

    private static void RegisterNumericBoxTypes(ToluaRuntime tolua)
    {
        LuaVm vm = tolua.Vm;

        tolua.DefineClass("UInt32")
            .AddMethod("__tostring", v =>
            {
                uint val = ReadUInt32Arg(tolua, v, 1);
                v.PushString(val.ToString(CultureInfo.InvariantCulture));
                return 1;
            })
            .AddMethod("__add", v =>
            {
                uint res = unchecked(ReadUInt32Arg(tolua, v, 1) + ReadUInt32Arg(tolua, v, 2));
                tolua.PushObject(new BoxedUInt32 { Value = res }, "UInt32");
                return 1;
            })
            .AddMethod("__sub", v =>
            {
                uint res = unchecked(ReadUInt32Arg(tolua, v, 1) - ReadUInt32Arg(tolua, v, 2));
                tolua.PushObject(new BoxedUInt32 { Value = res }, "UInt32");
                return 1;
            })
            .AddMethod("__mul", v =>
            {
                uint res = unchecked(ReadUInt32Arg(tolua, v, 1) * ReadUInt32Arg(tolua, v, 2));
                tolua.PushObject(new BoxedUInt32 { Value = res }, "UInt32");
                return 1;
            })
            .AddMethod("__div", v =>
            {
                uint rhs = ReadUInt32Arg(tolua, v, 2);
                if (rhs == 0) throw new LuaScriptException("Division by zero in UInt32");
                tolua.PushObject(new BoxedUInt32 { Value = ReadUInt32Arg(tolua, v, 1) / rhs }, "UInt32");
                return 1;
            })
            .AddMethod("__eq", v =>
            {
                v.PushBoolean(ReadUInt32Arg(tolua, v, 1) == ReadUInt32Arg(tolua, v, 2));
                return 1;
            })
            .AddMethod("__lt", v =>
            {
                v.PushBoolean(ReadUInt32Arg(tolua, v, 1) < ReadUInt32Arg(tolua, v, 2));
                return 1;
            })
            .Commit();

        vm.RegisterGlobalFunction("UInt32", v =>
        {
            uint val = ReadUInt32Arg(tolua, v, 1);
            tolua.PushObject(new BoxedUInt32 { Value = val }, "UInt32");
            return 1;
        });

        tolua.DefineClass("Int32")
            .AddMethod("__tostring", v =>
            {
                int val = ReadInt32Arg(tolua, v, 1);
                v.PushString(val.ToString(CultureInfo.InvariantCulture));
                return 1;
            })
            .AddMethod("__unm", v =>
            {
                int val = unchecked(-ReadInt32Arg(tolua, v, 1));
                tolua.PushObject(new BoxedInt32 { Value = val }, "Int32");
                return 1;
            })
            .AddMethod("__add", v =>
            {
                int res = unchecked(ReadInt32Arg(tolua, v, 1) + ReadInt32Arg(tolua, v, 2));
                tolua.PushObject(new BoxedInt32 { Value = res }, "Int32");
                return 1;
            })
            .AddMethod("__sub", v =>
            {
                int res = unchecked(ReadInt32Arg(tolua, v, 1) - ReadInt32Arg(tolua, v, 2));
                tolua.PushObject(new BoxedInt32 { Value = res }, "Int32");
                return 1;
            })
            .AddMethod("__mul", v =>
            {
                int res = unchecked(ReadInt32Arg(tolua, v, 1) * ReadInt32Arg(tolua, v, 2));
                tolua.PushObject(new BoxedInt32 { Value = res }, "Int32");
                return 1;
            })
            .AddMethod("__div", v =>
            {
                int rhs = ReadInt32Arg(tolua, v, 2);
                if (rhs == 0) throw new LuaScriptException("Division by zero in Int32");
                tolua.PushObject(new BoxedInt32 { Value = ReadInt32Arg(tolua, v, 1) / rhs }, "Int32");
                return 1;
            })
            .AddMethod("__eq", v =>
            {
                v.PushBoolean(ReadInt32Arg(tolua, v, 1) == ReadInt32Arg(tolua, v, 2));
                return 1;
            })
            .AddMethod("__lt", v =>
            {
                v.PushBoolean(ReadInt32Arg(tolua, v, 1) < ReadInt32Arg(tolua, v, 2));
                return 1;
            })
            .Commit();

        vm.RegisterGlobalFunction("Int32", v =>
        {
            int val = ReadInt32Arg(tolua, v, 1);
            tolua.PushObject(new BoxedInt32 { Value = val }, "Int32");
            return 1;
        });
    }

    private static uint ReadUInt32Arg(ToluaRuntime tolua, LuaVm vm, int idx)
    {
        if (vm.IsNoneOrNil(idx)) return 0;
        if (tolua.TryGetObject(idx) is BoxedUInt32 u) return u.Value;
        if (tolua.TryGetObject(idx) is BoxedInt32 i) return unchecked((uint)i.Value);
        if (vm.Type(idx) == LuaNative.LUA_TNUMBER) return unchecked((uint)(long)vm.ToNumber(idx));
        string s = vm.CheckString(idx);
        return s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? uint.Parse(s.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
            : uint.Parse(s, CultureInfo.InvariantCulture);
    }

    private static int ReadInt32Arg(ToluaRuntime tolua, LuaVm vm, int idx)
    {
        if (vm.IsNoneOrNil(idx)) return 0;
        if (tolua.TryGetObject(idx) is BoxedInt32 i) return i.Value;
        if (tolua.TryGetObject(idx) is BoxedUInt32 u) return unchecked((int)u.Value);
        if (vm.Type(idx) == LuaNative.LUA_TNUMBER) return (int)vm.ToNumber(idx);
        string s = vm.CheckString(idx);
        return s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? int.Parse(s.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
            : int.Parse(s, CultureInfo.InvariantCulture);
    }

    private static string FormatLuaValue(LuaVm vm, int idx)
    {
        int type = vm.Type(idx);
        switch (type)
        {
            case LuaNative.LUA_TNIL:
                return "nil";
            case LuaNative.LUA_TBOOLEAN:
                return vm.ToBoolean(idx) ? "true" : "false";
            case LuaNative.LUA_TNUMBER:
            case LuaNative.LUA_TSTRING:
                return vm.ToStringValue(idx) ?? string.Empty;
            default:
                vm.GetGlobal("tostring");
                vm.PushValue(idx);
                if (LuaNative.lua_pcall(vm.RawState, 1, 1, 0) == 0)
                {
                    string s = vm.ToStringValue(-1) ?? vm.TypeName(type);
                    vm.Pop(1);
                    return s;
                }
                vm.Pop(1);
                return vm.TypeName(type);
        }
    }
}
