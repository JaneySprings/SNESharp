-- Runs inside Mesen, and does what the debug server asks over a socket. One command in each line:
--   break A / clear A     stop at address A / no longer
--   step MODE SP CALLER LOW HIGH USER RANGES   continue to the next statement, see 'stepper'
--   read A N / write A B  memory, only while the game stands still
--   go / quit
-- Mesen goes through its list of callbacks while it calls one. So a callback only adds to the list (there is room for
-- it, see the end of this file), and what is not needed any more is removed between two frames.
local port, lines, first, last, reset = PORT, LINES, FIRST, LAST, RESET
local socket = require("socket.core")
local memory, exec = emu.memType.snesDebug, emu.callbackType.exec
local server = socket.tcp()
local active, hooks, ranges = {}, {}, {}
local step, stoppedAt = nil, nil
local command

-- Obeys the server until a command lets the game go on. Mesen ends a script that computes for more than a second, and
-- time spent waiting counts. That limit is for the main thread of the script, so this runs in a coroutine.
local function wait()
  coroutine.wrap(function()
    server:settimeout(nil)
    while true do
      local line = server:receive("*l")
      if not line then emu.stop(0) break end
      if command(line) then break end
    end
    server:settimeout(0)
  end)()
end

local function stop(reason, address, state)
  if reset then return end
  -- A breakpoint and a step can end at the same instruction.
  if stoppedAt == state["masterClock"] then return end
  stoppedAt = state["masterClock"]
  step = nil
  server:send(string.format("stopped %s %d %d\n", reason, address, state["cpu.sp"]))
  wait()
end

-- in:   the next statement anywhere
-- over: the next one in this function call, or after it returned
-- out:  the next one after it returned
-- SP is the stack pointer of the function call, CALLER the one after the return.
local function stepper(address)
  local s, kind = step, lines[address]
  if not s or not kind then return end
  local stops = false
  local state
  if s.mode == "in" or s.left then
    stops = true
  else
    state = emu.getState()
    local sp = state["cpu.sp"]
    if sp >= s.caller then
      if kind == 1 or not s.user then stops = true else s.left = true end -- returned into code of the SDK: on to the next own statement
    elseif s.mode == "over" and sp == s.sp and address >= s.low and address < s.high then
      stops = true
    end
  end
  if stops and (kind == 1 or not s.user) then stop("step", address, state or emu.getState()) end
end

command = function(line)
  local p = {}
  for word in line:gmatch("%S+") do p[#p + 1] = word end
  local address = tonumber(p[2])
  if p[1] == "break" then
    active[address] = true
    if not hooks[address] then
      hooks[address] = emu.addMemoryCallback(function()
        if active[address] then stop("breakpoint", address, emu.getState()) end
      end, exec, address, address)
    end
  elseif p[1] == "clear" then
    active[address] = nil
  elseif p[1] == "step" then
    step = { mode = p[2], sp = tonumber(p[3]), caller = tonumber(p[4]), low = tonumber(p[5]), high = tonumber(p[6]), user = p[7] == "1" }
    for low, high in (p[8] or (first .. "-" .. last)):gmatch("(%d+)-(%d+)") do
      local key = low .. "-" .. high
      if not ranges[key] then ranges[key] = { emu.addMemoryCallback(stepper, exec, tonumber(low), tonumber(high)), tonumber(low), tonumber(high) } end
    end
    return true
  elseif p[1] == "read" then
    local bytes = {}
    for i = 0, tonumber(p[3]) - 1 do bytes[#bytes + 1] = string.format("%02x", emu.read(address + i, memory)) end
    server:send(table.concat(bytes) .. "\n")
  elseif p[1] == "write" then
    emu.write(address, tonumber(p[3]), memory)
  elseif p[1] == "go" then
    return true
  elseif p[1] == "quit" then
    emu.stop(0)
    return true
  end
end

emu.addEventCallback(function()
  -- In a window the game began before this script. Start it again, so that the first statements can be looked at too.
  if reset then
    reset = false
    emu.reset()
  end
  while true do
    local line, problem = server:receive("*l")
    if problem == "closed" then emu.stop(0) end
    if not line then break end
    command(line)
  end
  for address, hook in pairs(hooks) do
    if not active[address] then emu.removeMemoryCallback(hook, exec, address, address) hooks[address] = nil end
  end
  if not step then
    for key, range in pairs(ranges) do emu.removeMemoryCallback(range[1], exec, range[2], range[3]) ranges[key] = nil end
  end
end, emu.eventType.endFrame)

local room = {}
for i = 1, 1024 do room[i] = emu.addMemoryCallback(function() end, exec, 0xFFFFFF, 0xFFFFFF) end
for i = 1, 1024 do emu.removeMemoryCallback(room[i], exec, 0xFFFFFF, 0xFFFFFF) end

server:settimeout(10)
assert(server:connect("127.0.0.1", port))
server:setoption("tcp-nodelay", true)
server:send("hello\n")
wait()
