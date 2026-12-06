-- UI only. Native loader starts the supervisor; no shell/process calls in Lua.
local cached,next_read,sequence=nil,0,0
local function request(command)
    if not cached or not cached.game_id then return end
    sequence=sequence+1
    json.dump_file('onimusha_haptics_request.json',{game_id=cached.game_id,supervisor_session=cached.supervisor_session,command=command,
        id=tostring(os.time())..':'..tostring(os.clock())..':'..sequence},-1)
end
re.on_draw_ui(function()
    if not imgui.tree_node('Onimusha Haptics Auto 3.18') then return end
    if os.clock()>=next_read then
        next_read=os.clock()+.5
        local ok,data=pcall(json.load_file,'onimusha_haptics_status.json')
        if ok then cached=data end
    end
    imgui.text('State: '..tostring(cached and cached.reason or 'Waiting for supervisor'))
    imgui.text('Worker generation: '..tostring(cached and cached.generation or 0))
    if imgui.button('Stop feedback (this game session)') then request('stop') end
    if imgui.button('Resume feedback') then request('resume') end
    if imgui.button('Restart output') then request('restart') end
    imgui.text('No game process is terminated by these buttons.')
    imgui.tree_pop()
end)
