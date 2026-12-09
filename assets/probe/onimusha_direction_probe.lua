-- Directional haptics discovery probe 0.29.0. Per-frame parry pose and opponent/strength research (parry target info, real damage hooks). Bounded incoming contact geometry candidates.
-- Reads field data and known player/engine accessors only. No effect output.
local PREFIX = 'onimusha_direction_probe'
local frame, sequence, next_control, next_sample, next_write = 0, 0, 0, 0, 0
local active, token, until_clock, started, started_wall = false, nil, 0, 0, 0
local samples, schemas, schema_handles, errors = {}, {}, {}, {}
local schema_count, schema_dirty, sample_count = 0, false, 0
local budget
local full_detail=false
local play_mode=false
local guard_address, hook_seq = nil, 0
local hook_events, hook_counts, hook_status = {}, {}, {}
local render_ticks, last_sim_clock = 0, 0
local enum_cache, previous_lifecycle, ui_pause = {}, nil, nil
local control_seen, control_revision, stop_reason = nil, nil, nil
local control_failures, heartbeat_timeouts, heartbeat_resumes = 0, 0, 0
local pending_confirmations, last_confirmation_frame = {}, -1000
local next_geometry, geometry_cache = 0, nil
local player_entity_address,player_character_object=nil,nil
local finisher_capture_until=0
local next_finisher_motion,finisher_motion_cache=0,nil
local weapon_sound_events,weapon_sound_seq={},0
local next_player_rig,player_rig_cache=0,nil
local rig_signature,rig_indices,rig_names=nil,{},{}
local HEARTBEAT_TIMEOUT = 10
-- 0.28.0 research state: per-frame defense pose ring and bounded research events.
local research_events,research_seq,research_once={},0,{}
local fast_frames,fast_seq,next_fast,fast_was_active=0,0,0,false
fast_frames={}
local player_character_type=nil
local target_sig,target_joint_idx=nil,{}
local enemy_weapon_retry={}
local last_attacker=nil
local next_incoming_research=0
local function now() return os.clock() end
local function attempt(label, f)
    local ok, result = pcall(f)
    if ok then return result end
    if errors[label] == nil and (function() local n=0; for _ in pairs(errors) do n=n+1 end; return n end)() < 24 then
        errors[label] = tostring(result):sub(1,240)
    end
end
local function relevant(name)
    local s = name:lower()
    for _, word in ipairs({'weapon','sword','blade','joint','motion','anim','frame','time','speed','rate',
        'health','life','guard','stamina','dead','damage','action','state','parry','deflect','hit','lockon','target','camera',
        'gauge','energy','spirit','aura','oni','deadheat','grapple','struggle','clash','bind','tension','slow','stop','counter',
        'baseaction','subaction','customdata','bank','id','current','phase','finish','cancel','category','index',
        'pause','scale','layer','value','valid','reserve','style','enable','remaining','count','boost','charge','gain',
        'owner','attacker','receiver','source','victim','attack','result','last','gameobject','transform','position','rotation','tip','handle','edge','draw','visible','active','equip','attach'}) do
        if s:find(word,1,true) then return true end
    end
    return false
end
local primitives = {['System.Boolean']=true,['System.Byte']=true,['System.SByte']=true,
    ['System.Int16']=true,['System.UInt16']=true,['System.Int32']=true,['System.UInt32']=true,
    ['System.Int64']=true,['System.UInt64']=true,['System.Single']=true,['System.Double']=true}
local function finite(v) return type(v)=='number' and v==v and v~=math.huge and v~=-math.huge end
local function schema(td)
    local name=td:get_full_name()
    if schema_handles[name] then return schema_handles[name] end
    if schema_count>=64 then return nil end
    local handles, output = {}, {name=name,fields={},methods={}}
    schema_handles[name]=handles; schemas[name]=output; schema_count=schema_count+1; schema_dirty=true
    local current=td
    for _=1,5 do
        if not current then break end
        for _,field in ipairs(current:get_fields()) do
            if #output.fields>=320 then break end
            local ft=field:get_type()
            local item={name=field:get_name(),type=ft:get_full_name(),static=field:is_static(),declaring=current:get_full_name()}
            output.fields[#output.fields+1]=item
            if not item.static and relevant(item.name) then handles[#handles+1]={field=field,info=item} end
        end
        for _,method in ipairs(current:get_methods()) do
            if #output.methods>=160 then break end
            local mn=method:get_name()
            if relevant(mn) then
                output.methods[#output.methods+1]={name=mn,parameters=method:get_num_params(),returns=method:get_return_type():get_full_name()}
            end
        end
        current=current:get_parent_type()
    end
    return handles
end
local function inspect(obj, depth, visited)
    if not obj then return nil end
    local td=obj:get_type_definition()
    local name=td:get_full_name()
    local address=tostring(obj.get_address and obj:get_address() or obj:address())
    local result={type=name,address=address,values={},objects={},opaque_numbers={}}
    if visited[address] then result.repeated=true; return result end
    visited[address]=true
    local fields=schema(td)
    if not fields then result.schema_limit=true; return result end
    for _,handle in ipairs(fields) do
        if budget<=0 then result.budget_limit=true; break end
        budget=budget-1
        local key=handle.info.declaring..'.'..handle.info.name
        local value=attempt(key,function() return handle.field:get_data(obj) end)
        if type(value)=='boolean' or (finite(value) and primitives[handle.info.type]) then
            result.values[key]=value
        elseif finite(value) then
            result.opaque_numbers[key]={declared_type=handle.info.type,raw=value}
        elseif value~=nil and (handle.info.type=='via.vec3' or handle.info.type=='via.vec4') then
            local v=attempt('vector:'..key,function()
                if finite(value.x) and finite(value.y) and finite(value.z) then return {x=value.x,y=value.y,z=value.z} end
            end)
            if v then result.values[key]=v end
        elseif value~=nil and depth>0 and not handle.info.type:find('System.',1,true) then
            local child=attempt('child:'..key,function() return inspect(value,depth-1,visited) end)
            if child then result.objects[key]=child end
        end
    end
    return result
end
-- Independent of the general 64-type discovery budget. Read fields only; never
-- invoke unknown contact/physics methods or retain managed objects after a hook.
local function contact_geometry_discovery(root)
    local out={vectors={},fields={},references={},coordinate_space='unverified',visited_fields=0,truncated=false}
    local seen={}
    local function walk(obj,depth,path)
        if not obj or out.visited_fields>=96 then out.truncated=true;return end
        local address=tostring(obj:get_address());if seen[address] then return end;seen[address]=true
        local td=obj:get_type_definition()
        for _=1,4 do
            if not td then break end
            for _,field in ipairs(td:get_fields()) do
                if out.visited_fields>=96 then out.truncated=true;return end
                if not field:is_static() then
                    out.visited_fields=out.visited_fields+1
                    local name=field:get_name();local typename=field:get_type():get_full_name()
                    local key=path..td:get_full_name()..'.'..name
                    out.fields[#out.fields+1]={field=key,type=typename}
                    local value=attempt('contact_field:'..key,function() return field:get_data(obj) end)
                    if value~=nil and (typename=='via.vec3' or typename=='via.vec4') then
                        local p=attempt('contact_vector:'..key,function()
                            if finite(value.x) and finite(value.y) and finite(value.z) then return {x=value.x,y=value.y,z=value.z} end
                        end)
                        if p and #out.vectors<16 then out.vectors[#out.vectors+1]={field=key,value=p,declared_type=typename} end
                    elseif value~=nil and depth>0 and not primitives[typename] and not typename:find('System.',1,true) then
                        local lower=name:lower()
                        if lower:find('hit',1,true) or lower:find('contact',1,true) or lower:find('collision',1,true) or lower:find('sensor',1,true) then
                            attempt('contact_child:'..key,function() walk(value,depth-1,key..'/') end)
                        else
                            attempt('contact_reference:'..key,function()
                                if #out.references<16 then out.references[#out.references+1]={field=key,type=typename,address=tostring(value:get_address())} end
                            end)
                        end
                    end
                end
            end
            td=td:get_parent_type()
        end
    end
    walk(root,2,'');out.available=#out.vectors>0
    return out
end
-- Normal play reads the already observed Position/Normal and owner references only.
-- Metadata is cached per type and emitted once, not repeated in every collision.
local contact_cache={}
local performance={sample_ms=0,full_write_ms=0,fast_write_ms=0,frame_max_ms=0,frames_over50ms=0,frames_over25ms=0}
local last_render_clock=nil
local function contact_geometry(root)
    if full_detail then return contact_geometry_discovery(root) end
    local td=root:get_type_definition();local typename=td:get_full_name();local cache=contact_cache[typename]
    local first=cache==nil
    if first then
        cache={handles={},fields={},truncated=false};contact_cache[typename]=cache
        local count=0
        for _=1,4 do
            if not td then break end
            for _,field in ipairs(td:get_fields()) do
                if count>=96 then cache.truncated=true;break end
                if not field:is_static() then
                    count=count+1
                    local name=field:get_name();local ft=field:get_type():get_full_name()
                    local key=td:get_full_name()..'.'..name
                    cache.fields[#cache.fields+1]={field=key,type=ft}
                    if ft=='via.vec3' or ft=='via.vec4' or name=='<AttackOwner>k__BackingField' or name=='<DamageOwner>k__BackingField' then
                        cache.handles[#cache.handles+1]={field=field,key=key,type=ft}
                    end
                end
            end
            if cache.truncated then break end
            td=td:get_parent_type()
        end
    end
    local out={vectors={},references={},fields=first and cache.fields or nil,coordinate_space='unverified',visited_fields=#cache.fields,truncated=cache.truncated}
    for _,h in ipairs(cache.handles) do
        local value=attempt('thin_contact:'..h.key,function() return h.field:get_data(root) end)
        if value~=nil then
            if h.type=='via.vec3' or h.type=='via.vec4' then
                local point=attempt('thin_vector:'..h.key,function()
                    if finite(value.x) and finite(value.y) and finite(value.z) then return {x=value.x,y=value.y,z=value.z} end
                end)
                if point and #out.vectors<16 then out.vectors[#out.vectors+1]={field=h.key,value=point,declared_type=h.type} end
            else
                attempt('thin_owner:'..h.key,function() out.references[#out.references+1]={field=h.key,type=h.type,address=tostring(value:get_address())} end)
            end
        end
    end
    out.available=#out.vectors>0;return out
end
-- Exact fields observed in the preceding schema. Reads work for managed objects
-- and copied ValueTypes; no action method or guessed gameplay getter is invoked.
local function fields_of(obj, names)
    if not obj then return nil end
    local output={}
    for _,name in ipairs(names) do
        local value=attempt('exact:'..name,function() return obj:get_field(name) end)
        if type(value)=='boolean' or finite(value) then output[name]=value end
    end
    return output
end
-- Direct bounded list reads bypass recursive owner traversal and System.List filtering.
local function outgoing_attack_results(entity,character)
    local info=entity:get_field('_AttackInfo')
    if not info then return {available=false,reason='no_attack_info'} end
    local output={available=true,clock=now(),info_address=tostring(info:get_address()),
        identity=fields_of(info,{'AttackInfoID','AttackStartTime','IsUseAttackCollision','<DisableDetectAttack>k__BackingField','<AttackVecSetElapsedFrame>k__BackingField'}),results={}}
    local attacker=info:get_field('<Attacker>k__BackingField')
    output.owner_is_player=attacker~=nil and character~=nil and tostring(attacker:get_address())==tostring(character:get_address())
    local list=info:get_field('_Results')
    if not list then output.available=false;output.reason='results_list_missing';return output end
    local count=list:get_field('_size');local items=list:get_field('_items')
    if not finite(count) or count<0 or count>4096 or not items then output.available=false;output.reason='invalid_result_list';return output end
    output.count=count;output.truncated=count>16
    local elements=items:get_elements()
    for i=1,math.min(count,16) do
        local entry=elements[i]
        if entry then
            local td=entry:get_type_definition();schema(td)
            local row={index=i,type=td:get_full_name(),address=tostring(entry:get_address()),values={},references={}}
            local read=0
            for _=1,4 do
                if not td then break end
                for _,field in ipairs(td:get_fields()) do
                    if read>=64 then break end
                    if not field:is_static() then
                        read=read+1
                        local key=td:get_full_name()..'.'..field:get_name()
                        local value=attempt('result_field:'..key,function() return field:get_data(entry) end)
                        if type(value)=='boolean' or finite(value) then row.values[key]={declared_type=field:get_type():get_full_name(),value=value}
                        elseif value~=nil then
                            local ref=attempt('result_reference:'..key,function() return {type=field:get_type():get_full_name(),address=tostring(value:get_address())} end)
                            if ref then row.references[key]=ref end
                        end
                    end
                end
                td=td:get_parent_type()
            end
            output.results[#output.results+1]=row
        end
    end
    return output
end
local function action_ids(character)
    local info=character:get_field('<CurrentActionInfo>k__BackingField')
    if not info then return nil end
    return {
        base=fields_of(info:get_field('<BaseActionID>k__BackingField'),{'_Category','_Index'}),
        sub=fields_of(info:get_field('<SubActionID>k__BackingField'),{'_Category','_Index'})
    }
end
local function enum_value(value)
    if finite(value) and value%1==0 then return value & 0xffffffff end
    if type(value)=='userdata' or type(value)=='table' then
        return attempt('enum_value',function()
            local n=value:get_field('value__')
            if finite(n) and n%1==0 then return n & 0xffffffff end
        end)
    end
end
local function decode_enum(td,value)
    local name=td:get_full_name()
    local map=enum_cache[name]
    if not map then
        map={}; enum_cache[name]=map
        local constants={}
        for _,field in ipairs(td:get_fields()) do
            if field:is_static() and field:get_type():get_full_name()==name then
                local raw=attempt('enum_constant:'..name..'.'..field:get_name(),function() return field:get_data(nil) end)
                local number=enum_value(raw)
                if number then
                    map[number]=map[number] or {}
                    map[number][#map[number]+1]=field:get_name()
                    constants[#constants+1]={name=field:get_name(),value=number}
                end
            end
        end
        schema(td)
        if schemas[name] then schemas[name].enum_constants=constants;schema_dirty=true end
    end
    local number=enum_value(value)
    return {type=name,value=number,names=number and map[number] or nil}
end
local function read_pause()
    if not sdk.find_type_definition('app.PauseManager') then return nil end
    local obj=sdk.get_managed_singleton('app.PauseManager')
    if not obj then return nil end
    local getter=obj:get_type_definition():get_method('get_IsPaused')
    if not getter or getter:get_num_params()~=0 then return nil end
    local value=obj:call('get_IsPaused')
    if type(value)=='boolean' then return value end
end
local function classify_lifecycle(g,paused)
    if paused==true then return 'paused' end
    if not g or not g.present then return 'absent' end
    local flags=g.flags or {}
    if flags['<IsCanceled>k__BackingField']==true then return 'canceled' end
    if flags['<IsFinish>k__BackingField']==true then return 'finished' end
    return 'candidate' -- Presence alone never means an ongoing blade lock.
end
local function grapple_lifecycle(supporter)
    if not supporter then return nil end
    local current=supporter:get_field('_CurrentGrappleInfo')
    local output={flow=fields_of(supporter,{'_CurrentFlowIndex'}),present=current~=nil}
    if current then
        output.address=tostring(current:get_address())
        output.flags=fields_of(current,{'<IsFinish>k__BackingField','<IsCanceled>k__BackingField',
            '<IsUpdatedAfterSetup>k__BackingField','<IsValidDamage>k__BackingField',
            '<IsValidPartnerAction>k__BackingField','<IsRequestFromFlow>k__BackingField'})
        -- Resolve numbers only against constants read from this exact enum.
        output.fixed_types={}
        for _,name in ipairs({'<GrappleType>k__BackingField','<Phase>k__BackingField'}) do
            local field=current:get_type_definition():get_field(name)
            if field then
                local td=field:get_type()
                schema(td)
                local value=attempt('fixed:'..name,function() return current:get_field(name) end)
                local row=decode_enum(td,value)
                if type(value)=='userdata' or type(value)=='table' then
                    budget=12
                    row.decoded=attempt('fixed_read:'..name,function() return inspect(value,0,{}) end)
                end
                output.fixed_types[name]=row
            end
        end
    end
    return output
end
local function engine_time()
    local td=sdk.find_type_definition('via.SceneManager')
    if not td then return {available=false} end
    local manager=sdk.get_native_singleton('via.SceneManager')
    if not manager or not td:get_method('get_CurrentScene') then return {available=false} end
    local scene=sdk.call_native_func(manager,td,'get_CurrentScene')
    if not scene then return {available=false} end
    schema(scene:get_type_definition())
    local output={available=true}
    if scene:get_type_definition():get_method('get_TimeScale') then
        output.scene_time_scale=scene:call('get_TimeScale')
    end
    return output
end
local function vector(value)
    if not value then return nil end
    if not finite(value.x) or not finite(value.y) or not finite(value.z) then return nil end
    return {x=value.x,y=value.y,z=value.z}
end
local function transform_of(obj)
    if not obj then return nil end
    local go=obj:call('get_GameObject')
    local transform=go and go:call('get_Transform')
    if not transform then return nil end
    local pos=vector(transform:call('get_Position'))
    local rot=transform:call('get_Rotation')
    return {position=pos,rotation=rot and finite(rot.x) and finite(rot.y) and finite(rot.z) and finite(rot.w)
        and {x=rot.x,y=rot.y,z=rot.z,w=rot.w} or nil}
end
local function classify(bits)
    if (bits & 536870912)~=0 then return 'dodge' end
    if (bits & 134217728)~=0 then return 'deflect' end
    if (bits & 268435456)~=0 then return 'parry' end
    if (bits & (16777216 | 33554432 | 67108864))~=0 then return 'guard' end
    return 'none'
end
local function weapon_gate_observation(weapon)
    local result={available=false,sword_ready=false,reason='weapon_fields_unavailable',entries={}}
    local list=weapon and weapon:get_field('_WeaponDataList')
    if not list then return result end
    local count=list:get_field('_size');local array=list:get_field('_items')
    if not finite(count) or count<0 or count>32 or not array then return result end
    local swords,others=0,0
    for _,entry in ipairs(array:get_elements()) do
        if entry then
            local gm=entry:get_field('WeaponGimmick')
            if gm then
                local td=gm:get_type_definition();local fields={}
                for _,name in ipairs({'<WeaponType>k__BackingField','<IsDraw>k__BackingField','_IsWeaponOn','_IsUseWeapon','<IsWeaponVisible>k__BackingField','_RequestWeaponMotionType','_IsDrawSelf'}) do
                    local field=td:get_field(name)
                    if field then
                        local value=field:get_data(gm)
                        if type(value)=='boolean' or finite(value) then fields[name]=value
                        else fields[name]=enum_value(value) end
                        if name=='_RequestWeaponMotionType' then fields.motion_type=decode_enum(field:get_type(),value) end
                    end
                end
                result.entries[#result.entries+1]=fields
                local kind=fields['<WeaponType>k__BackingField']
                if fields['_IsWeaponOn']==true and fields['_IsUseWeapon']==true and fields['<IsDraw>k__BackingField']==true then
                    if kind==0 and fields['<IsWeaponVisible>k__BackingField']==true then swords=swords+1
                    elseif kind~=2 then others=others+1 end
                end
            end
        end
    end
    result.available=true;result.sword_ready=swords==1 and others==0
    result.reason=result.sword_ready and 'sword_fields_candidate' or 'sheathed_other_or_ambiguous'
    result.candidate_semantics=true
    return result
end
local function boost_gauge_observation(boost)
    local timer=boost and boost:get_field('_Timer')
    if not timer then return {available=false,reason='timer_missing'} end
    local inner=timer:get_field('_Timer')
    if not inner then return {available=false,reason='timer_inner_missing'} end
    schema(inner:get_type_definition());budget=60
    local result={available=false,reason='remaining_max_api_unverified',timer=inspect(inner,0,{})}
    local td=inner:get_type_definition()
    result.getters={}
    for _,name in ipairs({'get_Timer','get_Enabled','get_IsTimeOut'}) do
        local method=td:get_method(name)
        if method and method:get_num_params()==0 then
            local value=attempt('timer_read:'..name,function() return inner:call(name) end)
            if finite(value) or type(value)=='boolean' then result.getters[name]=value end
        end
    end
    result.param=attempt('timer_param',function()
        local param=inner:get_field('_Param');if not param then return nil end
        local pt=param:get_type_definition();schema(pt);local values={}
        for _,field in ipairs(pt:get_fields()) do
            if not field:is_static() then
                local value=param:get_field(field:get_name())
                if finite(value) or type(value)=='boolean' then values[field:get_name()]=value end
            end
        end
        return {type=pt:get_full_name(),values=values}
    end)
    if td:get_method('get_RemainingTime') and td:get_method('get_LimitTime') then
        local remaining=inner:call('get_RemainingTime');local maximum=inner:call('get_LimitTime')
        if finite(remaining) and finite(maximum) and maximum>0 and remaining>=0 and remaining<=maximum then
            result.available=true;result.remaining=remaining;result.maximum=maximum;result.ratio=remaining/maximum;result.reason='timer_getter_pair_candidate'
        end
    end
    return result
end
local function quaternion_candidate(value)
    if value and finite(value.x) and finite(value.y) and finite(value.z) and finite(value.w) then
        return {x=value.x,y=value.y,z=value.z,w=value.w}
    end
end
local function player_rig_observation(character)
    local result={available=false,clock=now(),reason='player_rig_unavailable',entries={},space='getter_space_unverified'}
    local go=character and character:call('get_GameObject');local tr=go and go:call('get_Transform')
    if not tr or not tr:get_type_definition():get_method('get_Joints') then return result end
    local arr=tr:call('get_Joints');local joints=arr and (type(arr)=='table' and arr or arr:get_elements())
    if not joints then return result end
    local signature=tostring(tr:get_address())..':'..tostring(#joints)
    if signature~=rig_signature then
        rig_signature=signature;rig_indices={};rig_names={}
        for i=1,math.min(#joints,256) do
            local joint=joints[i];local td=joint and joint:get_type_definition()
            if td and td:get_method('get_Name') then
                local name=attempt('player_joint_name',function() return tostring(joint:call('get_Name')) end)
                rig_names[#rig_names+1]={index=i,name=name}
                local lower=name and string.lower(name) or ''
                if #rig_indices<12 and (string.find(lower,'hand',1,true) or string.find(lower,'wrist',1,true) or string.find(lower,'forearm',1,true)) then
                    rig_indices[#rig_indices+1]={index=i,name=name}
                end
            end
        end
    end
    result.names=full_detail and rig_names or nil;result.total=#joints;result.truncated=#joints>256
    for _,ref in ipairs(rig_indices) do
        local joint=joints[ref.index];local td=joint and joint:get_type_definition()
        if td then
            local item={index=ref.index,name=ref.name}
            if td:get_method('get_Position') then item.position=attempt('player_joint_position',function() return vector(joint:call('get_Position')) end) end
            if td:get_method('get_Rotation') then item.rotation=attempt('player_joint_rotation',function() return quaternion_candidate(joint:call('get_Rotation')) end) end
            if item.position then result.entries[#result.entries+1]=item;result.available=true end
        end
    end
    result.reason=result.available and 'named_hand_wrist_candidates' or 'no_matching_hand_wrist_positions'
    return result
end

local function blade_joint_observation(weapon)
    local result={available=false,clock=now(),reason='sword_joints_unavailable',contact_verified=false,entries={}}
    local list=weapon and weapon:get_field('_WeaponDataList')
    if not list then return result end
    local count=list:get_field('_size');local array=list:get_field('_items')
    if not finite(count) or count<0 or count>32 or not array then return result end
    local entries=array:get_elements()
    for i=1,math.min(count,16) do
        local entry=entries[i];local gm=entry and entry:get_field('WeaponGimmick')
        if gm and gm:get_field('<WeaponType>k__BackingField')==0 and gm:get_field('_IsWeaponOn')==true then
            local go=entry:get_field('<WeaponGimmickGameObj>k__BackingField')
            local tr=go and go:call('get_Transform')
            local item={weapon_type=0,index=i,joints={},reason='joint_getter_unavailable'}
            if tr and tr:get_type_definition():get_method('get_Joints') then
                local array_joints=tr:call('get_Joints')
                local joints=array_joints and (type(array_joints)=='table' and array_joints or array_joints:get_elements())
                if joints then
                    item.reason='joint_positions_candidates';item.truncated=#joints>64
                    for n=1,math.min(#joints,64) do
                        local joint=joints[n]
                        if joint then
                            local td=joint:get_type_definition();schema(td)
                            local point={index=n,type=td:get_full_name()}
                            if td:get_method('get_Name') then point.name=attempt('blade_joint_name',function() return joint:call('get_Name') end) end
                            if td:get_method('get_Position') then point.position=attempt('blade_joint_position',function() return vector(joint:call('get_Position')) end) end
                            if td:get_method('get_Rotation') then point.rotation=attempt('blade_joint_rotation',function() return quaternion_candidate(joint:call('get_Rotation')) end) end
                            if point.position then item.joints[#item.joints+1]=point;result.available=true end
                        end
                    end
                end
            end
            result.entries[#result.entries+1]=item
        end
    end
    if result.available then result.reason='candidate_joint_positions_space_unverified' end
    return result
end

local function geometry_of(weapon, player_position)
    if not weapon then return {available=false,reason='no_weapon_supporter'} end
    local list=weapon:get_field('_WeaponDataList')
    if not list then return {available=false,reason='no_weapon_list'} end
    local td=list:get_type_definition();schema(td)
    if not td:get_field('_items') or not td:get_field('_size') then
        return {available=false,reason='list_layout_unverified',type=td:get_full_name()}
    end
    local count=list:get_field('_size')
    local array=list:get_field('_items')
    if not finite(count) or count<0 or count>32 or not array then return {available=false,reason='invalid_list'} end
    local entries=array:get_elements()
    local output={available=true,count=count,clock=now(),entries={}}
    for i=1,math.min(count,16) do
        local entry=entries[i]
        if entry then
            local etd=entry:get_type_definition();schema(etd)
            local item={index=i,type=etd:get_full_name(),transforms={}}
            budget=30;item.discovery=inspect(entry,0,{})
            local component=attempt('weapon_component:'..i,function() return entry:get_field('WeaponGimmick') end)
            if component then
                budget=32
                item.gimmick=attempt('weapon_gimmick:'..i,function() return inspect(component,0,{}) end)
            end
            for _,field in ipairs(etd:get_fields()) do
                if not field:is_static() then
                    local typename=field:get_type():get_full_name()
                    if typename=='via.GameObject' or typename=='via.Transform' then
                        local value=field:get_data(entry)
                        if value then
                            local tr=typename=='via.GameObject' and value:call('get_Transform') or value
                            schema(tr:get_type_definition())
                            if typename=='via.GameObject' then schema(value:get_type_definition()) end
                            local pos=vector(tr:get_position())
                            local rot=tr:get_rotation()
                            local distance=nil
                            if pos and player_position then
                                distance=math.sqrt((pos.x-player_position.x)^2+(pos.y-player_position.y)^2+(pos.z-player_position.z)^2)
                            end
                            if pos then item.transforms[field:get_name()]={position=pos,type=typename,
                                address=tostring(value:get_address()),distance_to_player=distance,
                                rotation=rot and {x=rot.x,y=rot.y,z=rot.z,w=rot.w} or nil} end
                        end
                    end
                end
            end
            output.entries[#output.entries+1]=item
        end
    end
    return output
end
local function publish()
    local publish_began=now()
    sequence=sequence+1
    local data={format=8,probe_version='0.29.0',token=token,seq=sequence,active=active,
        clock=now(),wall_time=os.time(),performance=performance,samples=samples,sample_count=sample_count,errors=errors,
        hook_events=hook_events,hook_counts=hook_counts,hook_status=hook_status,weapon_sound_events=weapon_sound_events,
        render_ticks=render_ticks,last_simulation_clock=last_sim_clock,simulation_tick_age=now()-last_sim_clock,
        pause_observation={available=ui_pause~=nil,is_paused=ui_pause},
        stop_reason=stop_reason,control_diagnostics={read_failures=control_failures,
            heartbeat_age=control_seen and now()-control_seen or nil,timeouts=heartbeat_timeouts,resumes=heartbeat_resumes},
        limitations='Candidate fields are unverified. No inferred contact, bone identity or time scale is asserted.'}
    if play_mode then
        local essential={};local keys={'seq','elapsed','clock','frame','player_available','action_bits','action_ids','defense','grapple_lifecycle','pause_observation','targets','weapon_gate','boost_gauge','engine_time','motion_speeds','player_transform','camera_transform','player_rig','blade_joints','outgoing_attack_results'}
        for i=math.max(1,#samples-3),#samples do
            local row={};for _,key in ipairs(keys) do row[key]=samples[i][key] end;essential[#essential+1]=row
        end
        local recent_hooks={};for _,h in ipairs(hook_events) do if now()-h.clock<.4 then recent_hooks[#recent_hooks+1]=h end end
        local recent_sounds={};for _,h in ipairs(weapon_sound_events) do if now()-h.clock<.4 then recent_sounds[#recent_sounds+1]=h end end
        data.samples=essential;data.hook_events=recent_hooks;data.weapon_sound_events=recent_sounds;data.play_mode=true
    end
    attempt('write_state',function() return json.dump_file(PREFIX..'.json',data,-1) end)
    performance.full_write_ms=(now()-publish_began)*1000
    if schema_dirty and not play_mode then
        local ok=attempt('write_schema',function() return json.dump_file(PREFIX..'_schema.json',{format=1,token=token,types=schemas}) end)
        if ok then schema_dirty=false end
    end
end

-- ===== 0.28.0 parry research helpers (read-only field/getter access) =====
local function research(kind,data)
    if not active then return end
    research_seq=research_seq+1
    data=data or {};data.kind=kind;data.seq=research_seq;data.clock=now();data.frame=frame
    research_events[#research_events+1]=data
    if #research_events>24 then table.remove(research_events,1) end
    attempt('write_research',function() return json.dump_file('onimusha_parry_research.json',{format=1,probe_version='0.29.0',token=token,events=research_events},-1) end)
end
local function numeric_fields(obj,limit)
    if not obj then return nil end
    local td=obj:get_type_definition();if not td then return nil end
    local out={type=td:get_full_name(),values={},refs={}};local n=0
    for _=1,5 do
        if not td then break end
        for _,field in ipairs(td:get_fields()) do
            if n>=limit then out.truncated=true;return out end
            if not field:is_static() then
                n=n+1
                local key=td:get_full_name()..'.'..field:get_name();local ft=field:get_type():get_full_name()
                local value=attempt('rf:'..key,function() return field:get_data(obj) end)
                if type(value)=='boolean' or finite(value) then out.values[key]=value
                elseif value~=nil and (ft=='via.vec3' or ft=='via.vec4') then out.values[key]=attempt('rv:'..key,function() return vector(value) end)
                elseif value~=nil and #out.refs<32 then
                    attempt('rr:'..key,function() out.refs[#out.refs+1]={field=key,type=ft,address=value.get_address and tostring(value:get_address()) or nil} end)
                end
            end
        end
        td=td:get_parent_type()
    end
    return out
end
local function method_names(typename,words)
    local td=sdk.find_type_definition(typename);local out={}
    for _=1,5 do
        if not td then break end
        for _,m in ipairs(td:get_methods()) do
            local n=m:get_name();local l=n:lower()
            for _,w in ipairs(words) do if l:find(w,1,true) then out[#out+1]=td:get_full_name()..'.'..n..'('..m:get_num_params()..')';break end end
            if #out>=200 then return out end
        end
        td=td:get_parent_type()
    end
    return out
end
local function type_chain(obj)
    local out={};local td=obj and obj:get_type_definition()
    for _=1,8 do if not td then break end;out[#out+1]=td:get_full_name();td=td:get_parent_type() end
    return out
end
local function game_object_of(obj)
    if not obj then return nil end
    local td=obj:get_type_definition();local name=td and td:get_full_name() or ''
    if name=='via.GameObject' then return obj end
    if td and td:get_method('get_GameObject') then local go=obj:call('get_GameObject');if go then return go end end
    for _,f in ipairs({'<GameObject>k__BackingField','_GameObject','<Character>k__BackingField','_Character','<Owner>k__BackingField','_Owner','<Target>k__BackingField','_Target','<OwnerCharacter>k__BackingField'}) do
        local v=attempt('go_field:'..f,function() return obj:get_field(f) end)
        if v and type(v)=='userdata' and v.get_type_definition then
            local vt=v:get_type_definition()
            if vt and vt:get_full_name()=='via.GameObject' then return v end
            if vt and vt:get_method('get_GameObject') then local go=attempt('go_call:'..f,function() return v:call('get_GameObject') end);if go then return go end end
        end
    end
end
-- Any weapon type, optionally only the active one. Joint names/positions are candidates.
local function weapon_joints(weapon,max_joints,name_filter)
    local result={available=false,entries={}}
    local list=weapon and weapon:get_field('_WeaponDataList')
    if not list then return result end
    local count=list:get_field('_size');local array=list:get_field('_items')
    if not finite(count) or count<0 or count>32 or not array then return result end
    local entries=array:get_elements()
    for i=1,math.min(count,8) do
        local entry=entries[i];local gm=entry and entry:get_field('WeaponGimmick')
        if gm and gm:get_field('_IsWeaponOn')==true then
            local go=entry:get_field('<WeaponGimmickGameObj>k__BackingField');local tr=go and go:call('get_Transform')
            local item={weapon_type=gm:get_field('<WeaponType>k__BackingField'),index=i,joints={}}
            local arr=tr and tr:call('get_Joints');local joints=arr and (type(arr)=='table' and arr or arr:get_elements())
            if joints then
                item.total=#joints
                for n=1,math.min(#joints,64) do
                    local joint=joints[n]
                    if joint then
                        local name=attempt('wj_name',function() return tostring(joint:call('get_Name')) end)
                        if not name_filter or (name and name_filter[name]) then
                            local point={name=name,position=attempt('wj_pos',function() return vector(joint:call('get_Position')) end),rotation=attempt('wj_rot',function() return quaternion_candidate(joint:call('get_Rotation')) end)}
                            if point.position and #item.joints<max_joints then item.joints[#item.joints+1]=point;result.available=true end
                        end
                    end
                end
            end
            result.entries[#result.entries+1]=item
        end
    end
    return result
end
local BLADE_NAMES={root=true,Base=true,Blade_SCL_00=true,Blade_SCL_01=true,Blade_SCL_02=true,Blade_SCL_03=true}
local WEAPON_WORDS={'wep','weapon','wp_','sword','blade','katana','spear','axe','club','arms'}
local function enemy_weapon(go,address)
    if not player_character_type or (enemy_weapon_retry[address] or 0)>now() then return nil end
    local found=nil
    for _,typename in ipairs(player_character_type) do
        if typename:find('via.',1,true)==1 or typename:find('System.',1,true)==1 then break end
        local comp=attempt('enemy_comp:'..typename,function() return go:call('getComponent(System.Type)',sdk.typeof(typename)) end)
        if comp then
            local entity=nil
            local ctd=comp:get_type_definition()
            if ctd:get_method('get_CharacterEntity') then entity=attempt('enemy_entity_call',function() return comp:call('get_CharacterEntity') end) end
            for _,f in ipairs({'<CharacterEntity>k__BackingField','_CharacterEntity','<Entity>k__BackingField','_Entity'}) do
                if entity then break end
                entity=attempt('enemy_entity:'..f,function() return comp:get_field(f) end)
            end
            local weapon=entity and attempt('enemy_weapon_field',function() return entity:get_field('<Weapon>k__BackingField') end)
            local joints=weapon and attempt('enemy_weapon_joints',function() return weapon_joints(weapon,24,nil) end)
            found={component=typename,entity=entity and entity:get_type_definition():get_full_name() or nil,weapon=joints}
            if joints and joints.available then return found end
        end
    end
    enemy_weapon_retry[address]=now()+1
    return found
end

-- 0.29.0: find a GameObject other than the player's inside an object graph (fields only, bounded).
local function find_other_go(obj,exclude,depth,seen)
    if not obj or depth<0 then return nil end
    local ok_addr,addr=pcall(function() return tostring(obj:get_address()) end)
    if not ok_addr or seen[addr] then return nil end;seen[addr]=true
    local td=obj:get_type_definition();local n=0
    for _=1,4 do
        if not td then break end
        for _,field in ipairs(td:get_fields()) do
            if n>=48 then return nil end
            if not field:is_static() then
                n=n+1
                local ft=field:get_type();local ftn=ft:get_full_name()
                if not primitives[ftn] and not ftn:find('System.',1,true) and ftn~='via.vec3' and ftn~='via.vec4' and not ft:is_value_type() then
                    local v=attempt('fog:'..ftn,function() return field:get_data(obj) end)
                    if v and type(v)=='userdata' and v.get_type_definition then
                        local vt=v:get_type_definition();local vn=vt and vt:get_full_name() or ''
                        local go=nil
                        if vn=='via.GameObject' then go=v
                        elseif vt and vt:get_method('get_GameObject') then go=attempt('fog_go',function() return v:call('get_GameObject') end) end
                        if go and tostring(go:get_address())~=exclude then return go,td:get_full_name()..'.'..field:get_name() end
                        if not go and depth>0 then
                            local found,path=find_other_go(v,exclude,depth-1,seen)
                            if found then return found,td:get_full_name()..'.'..field:get_name()..'/'..path end
                        end
                    end
                end
            end
        end
        td=td:get_parent_type()
    end
end
local function position_of_go(go)
    local tr=go and go:call('get_Transform');return tr and vector(tr:call('get_Position'))
end
local function nearest_lockon_candidate(entity,exclude,origin)
    local lock=attempt('lk',function() return entity:get_field('<LockOnSupporter>k__BackingField') end)
    local list=lock and attempt('lk_list',function() return lock:get_field('_CandidateGameObjectList') end)
    if not list then return nil end
    local count=list:get_field('_size');local items=list:get_field('_items')
    if not finite(count) or count<1 or count>64 or not items then return nil end
    local best,bestd=nil,1e9;local elements=items:get_elements()
    for i=1,math.min(count,16) do
        local c=elements[i]
        local go=c and find_other_go(c,exclude,0,{})
        local pos=go and position_of_go(go)
        if pos and origin then
            local dx,dy,dz=pos.x-origin.x,pos.y-origin.y,pos.z-origin.z;local d=math.sqrt(dx*dx+dy*dy+dz*dz)
            if d<bestd then best,bestd=go,d end
        end
    end
    return best,bestd
end
local function enemy_entity_of(go)
    local comps={}
    for _,typename in ipairs({'app.CharacterBase','app.EnemyCharacter','app.EnemyCharacterBase'}) do
        local c=attempt('ee_comp:'..typename,function() return go:call('getComponent(System.Type)',sdk.typeof(typename)) end)
        if c then comps[#comps+1]=c end
    end
    if #comps==0 then
        local arr=attempt('ee_components',function() return go:call('get_Components') end)
        local list=arr and (type(arr)=='table' and arr or attempt('ee_elems',function() return arr:get_elements() end))
        for _,c in ipairs(list or {}) do
            local chain=type_chain(c)
            for _,n in ipairs(chain) do if n=='app.CharacterBase' then comps[#comps+1]=c;break end end
            if #comps>0 then break end
        end
    end
    for _,comp in ipairs(comps) do
        local ctd=comp:get_type_definition()
        for _,m in ipairs({'get_CharacterEntity','get_Entity','get_CharaEntity'}) do
            if ctd:get_method(m) then local e=attempt('ee_call:'..m,function() return comp:call(m) end);if e then return e,comp,m end end
        end
        for _,f in ipairs({'<CharacterEntity>k__BackingField','_CharacterEntity','<Entity>k__BackingField','_Entity','_CharaEntity'}) do
            local e=attempt('ee_field:'..f,function() return comp:get_field(f) end);if e then return e,comp,f end
        end
        return nil,comp,nil
    end
end
local enemy_resolve_logged={}
local function target_observation(entity,character)
    local out={available=false}
    local pgo=character and attempt('player_go',function() return character:call('get_GameObject') end)
    local exclude=pgo and tostring(pgo:get_address()) or ''
    local origin=pgo and attempt('player_pos',function() return position_of_go(pgo) end)
    local tt=nil
    local go,path=nil,nil
    local pti=attempt('parry_target_info',function() return entity:call('get_ParryTargetInfo') end)
    if pti then go,path=find_other_go(pti,exclude,1,{});if go then out.source='parry_target_info:'..path end end
    if not go then
        local guard=attempt('jg',function() return entity:get_field('<JustGuardSupporter>k__BackingField') end)
        local data=guard and attempt('jg_data',function() return guard:get_field('_Data') end)
        if data then go,path=find_other_go(data,exclude,1,{});if go then out.source='just_guard_data:'..path end end
    end
    if not go then
        local d;go,d=nearest_lockon_candidate(entity,exclude,origin)
        if go then out.source='nearest_lockon_candidate';out.distance=d end
    end
    if not go then return out end
    out.address=tostring(go:get_address())
    out.name=attempt('target_name',function() return tostring(go:call('get_Name')) end)
    out.is_last_attacker=last_attacker~=nil and last_attacker.go==out.address and now()-last_attacker.clock<2
    local tr=attempt('target_tr',function() return go:call('get_Transform') end)
    if tr then
        out.transform={position=attempt('target_pos',function() return vector(tr:call('get_Position')) end),rotation=attempt('target_rot',function() return quaternion_candidate(tr:call('get_Rotation')) end)}
        local arr=attempt('target_joints',function() return tr:call('get_Joints') end);local joints=arr and (type(arr)=='table' and arr or arr:get_elements())
        if joints then
            local sig=out.address..':'..#joints
            if sig~=target_sig then
                target_sig=sig;target_joint_idx={};local names={}
                for i=1,math.min(#joints,320) do
                    local j=joints[i];local n=j and attempt('tj_name',function() return tostring(j:call('get_Name')) end)
                    if n then names[#names+1]=n end
                end
                for pass=1,2 do
                    for i,n in ipairs(names) do
                        local l=n:lower();local hit=false
                        if pass==1 then for _,w in ipairs(WEAPON_WORDS) do if l:find(w,1,true) then hit=true;break end end
                        else hit=l:find('hand',1,true)~=nil end
                        if hit and #target_joint_idx<20 then target_joint_idx[#target_joint_idx+1]={index=i,name=n} end
                    end
                end
                research('target_skeleton',{name=out.name,address=out.address,source=out.source,total=#joints,names=names,selected=target_joint_idx,type_chain=type_chain(tt)})
            end
            out.joints={}
            for _,ref in ipairs(target_joint_idx) do
                local j=joints[ref.index]
                if j then
                    local p=attempt('tj_pos',function() return vector(j:call('get_Position')) end)
                    if p then out.joints[#out.joints+1]={name=ref.name,position=p,rotation=attempt('tj_rot',function() return quaternion_candidate(j:call('get_Rotation')) end)} end
                end
            end
        end
    end
    local ee,comp,how=attempt('enemy_entity',function() return enemy_entity_of(go) end)
    if ee then
        out.entity_type=attempt('ee_type',function() return ee:get_type_definition():get_full_name() end)
        out.attack_vector=attempt('ee_attack_vec',function() return vector(ee:call('get_AttackVectorDir')) end)
        out.local_attack_vector=attempt('ee_local_vec',function() return vector(ee:call('get_LastestLocalAttackVector')) end)
        local weapon=attempt('ee_weapon',function() return ee:get_field('<Weapon>k__BackingField') end)
        out.weapon=weapon and attempt('ee_weapon_joints',function() return weapon_joints(weapon,24,nil) end) or nil
    end
    if not enemy_resolve_logged[out.address] then
        enemy_resolve_logged[out.address]=true
        research('enemy_resolve',{name=out.name,source=out.source,component=comp and type_chain(comp) or nil,entity_via=how,entity=ee and type_chain(ee) or nil,
            component_fields=comp and numeric_fields(comp,80) or nil,entity_fields=ee and numeric_fields(ee,120) or nil,
            weapon_found=out.weapon and out.weapon.available or false})
    end
    out.available=true
    return out
end
local function research_confirmation(entity,character,row)
    if not research_once.methods then
        research_once.methods=true
        local words={'damage','guard','parry','hit','target','lock','attack','reaction','knock','power','level','force'}
        research('method_survey',{player_entity=method_names('app.cPlayerCharacterEntity',words),guard=method_names('app.cPlayerJustGuardSupporter',words),
            character_type=player_character_type,entity_type=type_chain(entity)})
    end
    local guard=attempt('rs_guard',function() return entity:get_field('<JustGuardSupporter>k__BackingField') end)
    local lock=attempt('rs_lock',function() return entity:get_field('<LockOnSupporter>k__BackingField') end)
    local tt=attempt('rs_tt',function() return entity:get_field('_TrackingTarget') end)
    local pti=attempt('rs_pti',function() return entity:call('get_ParryTargetInfo') end)
    local data=guard and attempt('rs_jgdata',function() return guard:get_field('_Data') end)
    local children={}
    if data then
        local dtd=data:get_type_definition()
        for _,field in ipairs(dtd and dtd:get_fields() or {}) do
            if #children>=4 then break end
            local ftn=field:get_type():get_full_name()
            if not field:is_static() and (ftn:find('Attack',1,true) or ftn:find('Info',1,true) or ftn:find('Data',1,true)) then
                local v=attempt('rs_child',function() return field:get_data(data) end)
                if v and type(v)=='userdata' and v.get_type_definition then children[#children+1]={field=field:get_name(),fields=numeric_fields(v,80)} end
            end
        end
    end
    research('parry_confirmed',{parry_target_info=numeric_fields(pti,120),just_guard_data=numeric_fields(data,120),just_guard_children=children,defense=row.defense,action_bits=row.action_bits,action_ids=row.action_ids,knockback=row.parry_knockback_world,
        guard=numeric_fields(guard,140),lockon=numeric_fields(lock,80),tracking=tt and numeric_fields(tt,60) or nil,tracking_chain=tt and type_chain(tt) or nil,
        last_attacker=last_attacker})
end
local function fast_pose(t)
    local manager=sdk.get_managed_singleton('app.PlayerManager')
    local info=manager and manager:call('getControllingPlayer')
    local entity=info and info:call('get_CharacterEntity');local character=info and info:call('get_Character')
    if not entity or not character then return end
    local bits=character:call('getActionState');local defense=classify(bits)
    local engaged=defense=='parry' or defense=='deflect' or defense=='guard' or (bits & 268435456)~=0
    if not engaged then
        if fast_was_active then fast_was_active=false;fast_frames={} end
        return
    end
    fast_was_active=true
    local began=now()
    fast_seq=fast_seq+1
    local weapon=attempt('fast_weapon',function() return entity:get_field('<Weapon>k__BackingField') end)
    local blades=weapon and attempt('fast_blade',function() return weapon_joints(weapon,8,BLADE_NAMES) end)
    if blades then
        blades.clock=t;local swords={}
        for _,e in ipairs(blades.entries) do if e.weapon_type==0 then swords[#swords+1]=e end end
        blades.entries=swords;blades.available=#swords>0
    end
    local frame_row={seq=fast_seq,clock=t,frame=frame,action_bits=bits,defense=defense,
        player_transform=attempt('fast_player_tr',function() return transform_of(character) end),
        camera_transform=attempt('fast_camera',function() return transform_of(sdk.get_primary_camera()) end),
        player_rig=attempt('fast_rig',function() return player_rig_observation(character) end),
        blade_joints=blades,target=attempt('fast_target',function() return target_observation(entity,character) end)}
    if frame_row.player_rig then frame_row.player_rig.clock=t end
    fast_frames[#fast_frames+1]=frame_row
    if #fast_frames>2 then table.remove(fast_frames,1) end
    local confirmations={}
    for _,h in ipairs(hook_events) do
        if h.name=='confirmed_defense:parry' and math.abs(t-h.clock)<.3 then confirmations[#confirmations+1]={name=h.name,clock=h.clock,result=h.result,seq=h.seq} end
    end
    attempt('write_parry_pose',function() return json.dump_file('onimusha_parry_pose.json',{
        format=2,probe_version='0.29.0',active=active,token=token,clock=t,
        pause_observation={available=ui_pause~=nil,is_paused=ui_pause},hook_events=confirmations,
        sample=frame_row,frames=fast_frames},-1) end)
    performance.fast_write_ms=(now()-began)*1000
end

local function record_hook(name, result, context)
    hook_counts[name]=(hook_counts[name] or 0)+1
    if result==false then return end -- Rejected checks are counted, not a blade-lock event.
    hook_seq=hook_seq+1
    hook_events[#hook_events+1]={seq=hook_seq,name=name,result=result,clock=now(),frame=frame,elapsed=now()-started,context=context}
    if #hook_events>64 then table.remove(hook_events,1) end
end
for _,name in ipairs({'checkBladeLockActionFromJustGuard','requestGrappleAfterJustGuardSlow',
    'stopGrappleAfterJustGuardSlow','resetGrappleAfterJustGuardInfo',
    'tryJustGuard','tryBlowJustGuard','tryChangeBlowJustGuard'}) do
    local ok,err=pcall(function()
        if not thread or not thread.get_hook_storage then error('Hook storage API unavailable') end
        local td=sdk.find_type_definition('app.cPlayerJustGuardSupporter')
        local method=td and td:get_method(name)
        if not method then error('Method unavailable') end
        sdk.hook(method,function(args)
            local storage=thread.get_hook_storage()
            storage.direction_probe_token=nil
            if not active or not guard_address then return end
            attempt('hook_pre:'..name,function()
                local obj=sdk.to_managed_object(args[2])
                if obj and tostring(obj:get_address())==guard_address then storage.direction_probe_token=token end
            end)
        end,function(retval)
            attempt('hook_post:'..name,function()
                if not active or thread.get_hook_storage().direction_probe_token~=token then return end
                if name=='checkBladeLockActionFromJustGuard' or name=='tryJustGuard' or name=='tryBlowJustGuard' or name=='tryChangeBlowJustGuard' then
                    local accepted=(sdk.to_int64(retval) & 255)~=0
                    record_hook(accepted and name..':true' or name..':false',accepted)
                    if accepted and name~='checkBladeLockActionFromJustGuard' then
                        pending_confirmations[#pending_confirmations+1]={frame=frame,clock=now(),source=name}
                        if #pending_confirmations>8 then table.remove(pending_confirmations,1) end
                    end
                else record_hook(name) end
            end)
            return retval
        end)
    end)
    hook_status[name]=ok and 'installed' or tostring(err)
end
-- Same player impact callback used by the original bridge; never invoke it ourselves.
do
    local ok,err=pcall(function()
        local td=sdk.find_type_definition('app.cPlayerCharacterEntity')
        local method=td and td:get_method('attackBreakImpactNotice')
        if not method then error('Player impact method unavailable') end
        sdk.hook(method,function(args)
            if not active or not player_entity_address or not player_character_object then return end
            attempt('player_issen_impact',function()
                local entity=sdk.to_managed_object(args[2])
                if not entity or tostring(entity:get_address())~=player_entity_address then return end
                local bits=player_character_object:call('getActionState')
                local qualified=(bits & 524288)~=0
                finisher_capture_until=now()+8 -- Collect every player attack-break type, including the observed stagger finisher.
                record_hook(qualified and 'player_issen_impact' or 'player_attack_break_other',true,
                    {action_bits=bits,action_ids=action_ids(player_character_object)})
            end)
        end,function(retval) return retval end)
    end)
    hook_status['attackBreakImpactNotice']=ok and 'installed' or tostring(err)
end
-- Observe multiple player hit paths. Entry/scope counters distinguish an inert hook from rejected ownership.
for _,method_name in ipairs({'onHitAttackPostProcess','onHitAttackPreProcess','evAttackSensorHitProcess'}) do
    local ok,err=pcall(function()
        local td=sdk.find_type_definition('app.cPlayerCharacterEntity')
        local method=td and td:get_method(method_name)
        if not method then error('Player hit method unavailable') end
        local key='finisher_hit_'..method_name
        sdk.hook(method,function(args)
            local storage=thread.get_hook_storage();storage[key]=nil
            if not active then return end
            hook_counts['hit:'..method_name..':entered']=(hook_counts['hit:'..method_name..':entered'] or 0)+1
            attempt('hit_pre:'..method_name,function()
                local entity=sdk.to_managed_object(args[2])
                if not entity or not player_entity_address or tostring(entity:get_address())~=player_entity_address then
                    hook_counts['hit:'..method_name..':owner_rejected']=(hook_counts['hit:'..method_name..':owner_rejected'] or 0)+1
                    return
                end
                hook_counts['hit:'..method_name..':player']=(hook_counts['hit:'..method_name..':player'] or 0)+1
                if not player_character_object then return end
                local bits=player_character_object:call('getActionState')
                local context={method=method_name,action_bits=bits,action_ids=action_ids(player_character_object),arguments={}}
                local param_ok,param_count=pcall(function() return method:get_num_params() end)
                for _,slot in ipairs(param_ok and param_count>=2 and {3,4} or {3}) do
                    attempt('hit_arg:'..method_name..':'..slot,function()
                        local hit=sdk.to_managed_object(args[slot]);if not hit then return end
                        local htd=hit:get_type_definition();if not htd then return end
                        local item={slot=slot,type=htd:get_full_name(),address=tostring(hit:get_address())}
                        if htd:get_method('get_AttackUniqueID') then item.attack_id=tostring(hit:call('get_AttackUniqueID')) end
                        if htd:get_method('get_HitID') then item.hit_id=tostring(hit:call('get_HitID')) end
                        if slot==3 then
                            context.hit_address=item.address;context.attack_id=item.attack_id;context.hit_id=item.hit_id
                        end
                        if method_name=='evAttackSensorHitProcess' then
                            item.contact_geometry=attempt('incoming_contact_geometry',function() return contact_geometry(hit) end)
                        end
                        if full_detail and (bits & 262144)~=0 then budget=30;item.fields=inspect(hit,1,{}) end
                        context.arguments[#context.arguments+1]=item
                    end)
                end
                if not context.hit_address then
                    hook_counts['hit:'..method_name..':payload_missing']=(hook_counts['hit:'..method_name..':payload_missing'] or 0)+1
                end
                storage[key]={token=token,context=context}
            end)
        end,function(retval)
            local storage=thread.get_hook_storage();local captured=storage[key];storage[key]=nil
            if active and captured and captured.token==token then
                attempt('hit_post:'..method_name,function()
                    captured.context.return_value=method_name~='onHitAttackPostProcess' and sdk.to_int64(retval) or nil
                    local event=method_name=='evAttackSensorHitProcess' and 'player_attack_sensor_hit' or method_name=='onHitAttackPreProcess' and 'player_attack_hit_pre' or 'player_attack_hit'
                    record_hook(event,true,captured.context)
                end)
            end
            return retval
        end)
    end)
    hook_status[method_name]=ok and 'installed' or tostring(err)
end
-- 0.28.0: incoming hits on the player (attacker and strength candidates). Only hooked when the
-- first parameter is a managed reference type, so no value is reinterpreted as an object.
for _,method_name in ipairs({'evHitDamagePreProcess','evHitDamageProcess'}) do
    local ok,err=pcall(function()
        local td=sdk.find_type_definition('app.cPlayerCharacterEntity')
        local method=td and td:get_method(method_name)
        if not method then error('method unavailable') end
        local params=method:get_param_types()
        local first=params and params[1]
        if not first or first:is_value_type() then error('first parameter is not a reference type') end
        sdk.hook(method,function(args)
            if not active or not player_entity_address then return end
            attempt('incoming:'..method_name,function()
                local entity=sdk.to_managed_object(args[2])
                if not entity or tostring(entity:get_address())~=player_entity_address then return end
                hook_counts['incoming:'..method_name]=(hook_counts['incoming:'..method_name] or 0)+1
                local hit=sdk.to_managed_object(args[3]);if not hit then return end
                local owner=nil
                for _,f in ipairs({'<AttackOwner>k__BackingField','<Attacker>k__BackingField','_Attacker','<AttackerCharacter>k__BackingField','_AttackOwner'}) do
                    owner=attempt('incoming_owner:'..f,function() return hit:get_field(f) end);if owner then break end
                end
                if not research_once['incoming_schema:'..method_name] then
                    research_once['incoming_schema:'..method_name]=true
                    research('incoming_schema',{method=method_name,hit=numeric_fields(hit,200),type_chain=type_chain(hit)})
                end
                local go=owner and attempt('incoming_owner_go',function() return game_object_of(owner) end)
                local bits=player_character_object and player_character_object:call('getActionState') or 0
                local defense=classify(bits)
                if go then last_attacker={go=tostring(go:get_address()),name=attempt('incoming_name',function() return tostring(go:call('get_Name')) end),clock=now(),owner_type=owner:get_type_definition():get_full_name(),defense=defense} end
                local t=now()
                if defense=='parry' or defense=='deflect' or defense=='guard' or (bits & 268435456)~=0 or t>=next_incoming_research then
                    next_incoming_research=t+.5
                    research('incoming_hit',{method=method_name,defense=defense,action_bits=bits,hit=numeric_fields(hit,140),owner_chain=owner and type_chain(owner) or nil,attacker=last_attacker})
                end
            end)
        end,function(retval) return retval end)
    end)
    hook_status['incoming:'..method_name]=ok and 'installed' or tostring(err)
end
-- Exact result registration method discovered in cCharacterAttackInfo metadata.
do
    local ok,err=pcall(function()
        local td=sdk.find_type_definition('app.cCharacterAttackInfo');local method=td and td:get_method('registResult')
        if not method then error('Attack result registration unavailable') end
        sdk.hook(method,function(args)
            local storage=thread.get_hook_storage();storage.finisher_result_registration=nil
            if not active or not player_character_object then return end
            attempt('result_registration_pre',function()
                local info=sdk.to_managed_object(args[2]);if not info then return end
                local attacker=info:get_field('<Attacker>k__BackingField')
                if not attacker or tostring(attacker:get_address())~=tostring(player_character_object:get_address()) then return end
                local manager=sdk.get_managed_singleton('app.PlayerManager');local player=manager and manager:call('getControllingPlayer');local entity=player and player:call('get_CharacterEntity')
                local ids=action_ids(player_character_object)
                if not entity or not ids or not ids.base or ids.base._Category~=2 or ids.base._Index~=72 then return end
                local list=info:get_field('_Results')
                storage.finisher_result_registration={token=token,entity=entity,character=player_character_object,address=tostring(info:get_address()),before_count=list and list:get_field('_size'),ids=ids,bits=player_character_object:call('getActionState')}
            end)
        end,function(retval)
            local storage=thread.get_hook_storage();local captured=storage.finisher_result_registration;storage.finisher_result_registration=nil
            if active and captured and captured.token==token then
                attempt('result_registration_post',function()
                    local result=outgoing_attack_results(captured.entity,captured.character)
                    if result and result.info_address==captured.address then
                        record_hook('player_attack_result_registered',true,{action_ids=captured.ids,action_bits=captured.bits,before_count=captured.before_count,attack_results=result})
                        next_write=0;next_sample=0
                    end
                end)
            end
            return retval
        end)
    end)
    hook_status['registResult']=ok and 'installed' or tostring(err)
end
-- Observe the same read-only player sound request used by the original bridge.
-- IDs are recorded for correlation only, never guessed to be sheath events.
do
    local ok,err=pcall(function()
        local td=sdk.find_type_definition('soundlib.SoundManager')
        local method=td and td:get_method('postRequestInfo')
        if not method then error('Sound request method unavailable') end
        sdk.hook(method,function(args)
            if not active then return end
            attempt('weapon_sound_request',function()
                local info=sdk.to_managed_object(args[2]);if not info then return end
                local src=info:call('get_SrcGameObj');if not src then return end
                local name=src:call('get_Name')
                if name~='Player_00' and name~='effect_Player_00' then return end
                weapon_sound_seq=weapon_sound_seq+1
                weapon_sound_events[#weapon_sound_events+1]={seq=weapon_sound_seq,event=tostring(info:call('get_EventId')),source=name,clock=now(),elapsed=now()-started,frame=frame}
                if #weapon_sound_events>256 then table.remove(weapon_sound_events,1) end
            end)
        end,function(retval)return retval end)
    end)
    hook_status.weapon_sound_request=ok and 'installed' or tostring(err)
end
local function refresh_control(t)
    if t>=next_control then
        next_control=t+.5
        local control=attempt('control',function() return json.load_file(PREFIX..'_control.json') end)
        local valid=type(control)=='table' and type(control.enabled)=='boolean' and type(control.token)=='string'
            and #control.token>0 and finite(control.timestamp)
        local age=valid and os.time()-control.timestamp or 999
        local revision=valid and (tonumber(control.heartbeat_seq) or control.timestamp) or nil
        if not valid then control_failures=control_failures+1 end
        if valid then full_detail=control.full_probe_detail==true;play_mode=control.play_mode==true end
        if valid and control.enabled==true and age>=-2 and age<=HEARTBEAT_TIMEOUT then
            if token~=control.token then
                token=control.token; samples={}; schemas={}; schema_handles={}; errors={}
                guard_address=nil;player_entity_address=nil;player_character_object=nil;finisher_capture_until=0;next_finisher_motion=0;finisher_motion_cache=nil; hook_seq=0; hook_events={}; hook_counts={};weapon_sound_events={};weapon_sound_seq=0
                enum_cache={};previous_lifecycle=nil;ui_pause=nil
                pending_confirmations={};last_confirmation_frame=-1000
                research_events={};research_seq=0;research_once={};enemy_resolve_logged={};fast_frames={};fast_seq=0;fast_was_active=false;target_sig=nil;target_joint_idx={};enemy_weapon_retry={};last_attacker=nil
                next_geometry=0;geometry_cache=nil
                schema_count=0; schema_dirty=true; sample_count=0; contact_cache={};performance={sample_ms=0,full_write_ms=0,fast_write_ms=0,frame_max_ms=0,frames_over50ms=0,frames_over25ms=0};last_render_clock=nil; started=t; started_wall=os.time()
                until_clock=play_mode and t+30 or t+math.min(600,math.max(5,tonumber(control.seconds) or 90))
                control_seen=t;control_revision=revision;stop_reason=nil
                control_failures=0;heartbeat_timeouts=0;heartbeat_resumes=0
                active=true; next_sample=t; next_write=t
            elseif revision and revision>control_revision then
                control_seen=t;control_revision=revision
                if play_mode then until_clock=t+30 end
                if not active and stop_reason=='heartbeat_timeout' and t<until_clock then
                    active=true;stop_reason=nil;heartbeat_resumes=heartbeat_resumes+1
                    next_sample=t;next_write=t -- Keep sequence and original deadline.
                end
            end
        elseif valid and control.enabled==false and control.token==token
            and revision and revision>=control_revision then
            if active or stop_reason=='heartbeat_timeout' then
                active=false;stop_reason='collector_stop';publish()
            end
        end
        if active and control_seen and t-control_seen>HEARTBEAT_TIMEOUT then
            active=false;stop_reason='heartbeat_timeout';heartbeat_timeouts=heartbeat_timeouts+1;publish()
        end
    end
end
re.on_application_entry('LateUpdateBehavior',function()
    frame=frame+1
    local t=now()
    last_sim_clock=t
    refresh_control(t)
    if not active then return end
    if t>=until_clock or (not play_mode and os.time()-started_wall>605) then active=false;stop_reason='duration_limit';publish(); return end
    if t>=next_sample then
        next_sample=t+.05
        local began=now()
        local row={frame=frame,clock=t,elapsed=t-started,wall_time=os.time()}
        budget=100
        attempt('sample',function()
            local manager=sdk.get_managed_singleton('app.PlayerManager')
            local info=manager and manager:call('getControllingPlayer')
            local entity=info and info:call('get_CharacterEntity')
            local character=info and info:call('get_Character')
            row.player_available=entity~=nil and character~=nil
            guard_address=nil
            player_entity_address=entity and tostring(entity:get_address()) or nil
            player_character_object=character
            if character then
                budget=50
                if not player_character_type then player_character_type=type_chain(character) end
                row.action_bits=character:call('getActionState')
                row.defense=classify(row.action_bits)
                for i=#pending_confirmations,1,-1 do
                    local confirmation=pending_confirmations[i]
                    if frame-confirmation.frame>3 or t-confirmation.clock>.15 then
                        table.remove(pending_confirmations,i)
                    elseif row.defense=='parry' or row.defense=='deflect' then
                        if frame-last_confirmation_frame>2 then
                            record_hook('confirmed_defense:'..row.defense,true)
                            attempt('research_confirmation',function() research_confirmation(entity,character,row) end)
                            last_confirmation_frame=frame
                        end
                        table.remove(pending_confirmations,i)
                    end
                end
                row.action_ids=attempt('action_ids',function() return action_ids(character) end)
                -- Passive outgoing-hit/target evidence; field names verified in this game's collected metadata.
                if row.action_ids and row.action_ids.base and row.action_ids.base._Category==2 and row.action_ids.base._Index==72 then
                    row.outgoing_attack_results=attempt('outgoing_attack_results',function() return outgoing_attack_results(entity,character) end)
                    row.player_hit_supporters={}
                    for _,field in ipairs(full_detail and {'<HitTargetSupporter>k__BackingField','<AttackInfoSupporter>k__BackingField','<LockOnSupporter>k__BackingField','_TrackingTarget','_AttackInfo'} or {}) do
                        budget=55
                        row.player_hit_supporters[field]=attempt('outgoing_evidence:'..field,function()
                            local obj=entity:get_field(field)
                            return obj and inspect(obj,2,{}) or nil
                        end)
                    end
                end
                if full_detail and t<=finisher_capture_until then
                    if t>=next_finisher_motion then
                        next_finisher_motion=t+.1
                        finisher_motion_cache=attempt('finisher_motion',function()
                            local output={}
                            local etd=entity:get_type_definition()
                            for _,getter in ipairs({'get_BaseBasicMotionSeq','get_SubBasicMotionSeq'}) do
                                if etd:get_method(getter) then
                                    local seq=entity:call(getter)
                                    budget=35
                                    if seq then output[getter]=inspect(seq,1,{}) end
                                end
                            end
                            return output
                        end)
                    end
                    row.finisher_motion=finisher_motion_cache
                end
                if full_detail then row.character=attempt('character_fields',function() return inspect(character,0,{}) end) end
                for _,name in ipairs(full_detail and {'<CurrentActionInfo>k__BackingField','MotionBeginArguments'} or {}) do
                    local obj=attempt('character_target:'..name,function() return character:get_field(name) end)
                    if obj then budget=24; row[name]=attempt('character_read:'..name,function() return inspect(obj,1,{}) end) end
                end
            end
            if entity then
                row.player_transform=attempt('player_transform',function() return transform_of(character) end)
                attempt('entity_schema',function() schema(entity:get_type_definition()) end)
                row.targets={}
                for _,name in ipairs({'<JustGuardSupporter>k__BackingField','<GrappleTrackSupporter>k__BackingField',
                    '<GrappleRequestFlosSupporter>k__BackingField','<DeadHeatSupporter>k__BackingField',
                    '<Weapon>k__BackingField','<GuardController>k__BackingField',
                    '<WorkRateSupporter>k__BackingField','<HitStopSupporter>k__BackingField',
                    '<SoulBoostSupporter>k__BackingField','<BladeLockChecker>k__BackingField'}) do
                    local obj=attempt('target:'..name,function() return entity:get_field(name) end)
                    if obj then
                        if name=='<JustGuardSupporter>k__BackingField' then guard_address=tostring(obj:get_address()) end
                        budget=45
                        if full_detail then row.targets[name]=attempt('target_read:'..name,function() return inspect(obj,1,{}) end)
                        elseif name=='<SoulBoostSupporter>k__BackingField' then
                            local boost=attempt('boost_active_flag',function() return obj:get_field('<IsSoulBoost>k__BackingField') end)
                            row.targets[name]={values={['app.cCharacterSoulBoostSupporter.<IsSoulBoost>k__BackingField']=type(boost)=='boolean' and boost or nil}}
                            if boost==false then row.targets[name].values['app.cCharacterSoulBoostSupporter.<IsSoulBoost>k__BackingField']=false end
                        end
                        if name=='<Weapon>k__BackingField' then
                            row.weapon_gate=attempt('weapon_gate',function() return weapon_gate_observation(obj) end)
                            local base_action=row.action_ids and row.action_ids.base
                            local finish_motion=base_action and base_action._Category==4 and (base_action._Index==46 or base_action._Index==47 or base_action._Index==86 or base_action._Index==87 or base_action._Index==88)
                            if row.defense=='parry' or row.defense=='deflect' or row.defense=='guard' or (row.action_bits & 524288)~=0 or finish_motion or t<=finisher_capture_until then
                                row.blade_joints=attempt('blade_joints',function() return blade_joint_observation(obj) end)
                                if t>=next_player_rig then
                                    next_player_rig=t+.05
                                    player_rig_cache=attempt('player_rig',function() return player_rig_observation(character) end)
                                end
                                row.player_rig=player_rig_cache
                            end
                            if full_detail and t>=next_geometry then
                                next_geometry=t+((row.defense=='parry' or row.defense=='deflect' or (row.action_bits & 524288)~=0) and .1 or .25)
                                geometry_cache=attempt('weapon_geometry',function() return geometry_of(obj,row.player_transform and row.player_transform.position) end)
                            end
                            row.weapon_geometry=full_detail and geometry_cache or nil
                        elseif name=='<SoulBoostSupporter>k__BackingField' then
                            row.boost_gauge=attempt('boost_gauge',function() return boost_gauge_observation(obj) end)
                        elseif name=='<JustGuardSupporter>k__BackingField' then
                            row.parry_knockback_world=attempt('parry_direction',function() return vector(obj:get_field('_JustParryKnockbackDir')) end)
                        end
                        if name=='<GrappleRequestFlosSupporter>k__BackingField' then
                            row.grapple_lifecycle=attempt('grapple_lifecycle',function() return grapple_lifecycle(obj) end)
                        end
                    end
                end
            end
            if character then
                row.motion=attempt('motion_component',function()
                    local go=character:call('get_GameObject')
                    if not go or not sdk.find_type_definition('via.motion.Motion') then return nil end
                    local method=go:get_type_definition():get_method('getComponent(System.Type)')
                    if not method then return nil end
                    local motion=go:call('getComponent(System.Type)',sdk.typeof('via.motion.Motion'))
                    if motion then
                        row.motion_speeds={}
                        for _,getter in ipairs({'get_PlaySpeed','get_SecondaryPlaySpeed','get_CurrentPlaySpeed'}) do
                            if motion:get_type_definition():get_method(getter) then
                                local speed=attempt('motion_speed:'..getter,function() return motion:call(getter) end)
                                if finite(speed) then row.motion_speeds[getter]=speed end
                            end
                        end
                    end
                    budget=40
                    return full_detail and motion and inspect(motion,1,{}) or nil
                end)
            end
            local camera=sdk.get_primary_camera()
            if camera then
                budget=30
                row.camera_transform=attempt('camera_transform',function() return transform_of(camera) end)
                if full_detail then row.camera=attempt('camera_fields',function() return inspect(camera,1,{}) end) end
            end
            if row.camera_transform and row.parry_knockback_world then
                local q=row.camera_transform.rotation;local v=row.parry_knockback_world
                if q then
                    local length=math.sqrt(v.x*v.x+v.y*v.y+v.z*v.z)
                    row.direction_candidates={kind='parry_knockback_not_blade_contact',world=v,
                        camera_right_projection=length>.0001 and
                        (v.x*(1-2*(q.y*q.y+q.z*q.z))+v.y*2*(q.x*q.y+q.z*q.w)+v.z*2*(q.x*q.z-q.y*q.w))/length or nil}
                end
            end
            row.engine_time=attempt('engine_time',engine_time)
            ui_pause=attempt('pause_getter',read_pause)
            row.pause_observation={available=ui_pause~=nil,is_paused=ui_pause}
            row.lifecycle_status=classify_lifecycle(row.grapple_lifecycle,ui_pause)
            local g=row.grapple_lifecycle or {}
            local lifecycle_key=row.lifecycle_status..':'..(g.address or '')
            if previous_lifecycle~=lifecycle_key then
                row.lifecycle_transition={from=previous_lifecycle,to=lifecycle_key}
                previous_lifecycle=lifecycle_key
            end
            row.pause_sources={}
            for _,name in ipairs(full_detail and {'app.AppPadVibrationManager','app.PauseManager','app.GamePauseManager'} or {}) do
                attempt('pause_source:'..name,function()
                    if not sdk.find_type_definition(name) then return end
                    local obj=sdk.get_managed_singleton(name)
                    if obj then
                        budget=16
                        row.pause_sources[name]=inspect(obj,0,{})
                    end
                end)
            end
        end)
        row.probe_ms=(now()-began)*1000;performance.sample_ms=row.probe_ms
        sample_count=sample_count+1; row.seq=sample_count
        -- 0.28.0: the per-frame defense path below replaces the 50ms pose file.
        samples[#samples+1]=row
        if #samples>12 then table.remove(samples,1) end
    end
    if t>=next_fast then next_fast=t+.011; attempt('fast_pose',function() fast_pose(t) end) end
    if t>=next_write then next_write=t+(play_mode and .05 or .1); publish() end
end)
-- A render heartbeat is evidence of a stalled simulation callback, not by
-- itself a pause verdict. Loading, loss of focus and stalls can look similar.
re.on_frame(function()
    local render_clock=now()
    if active and ui_pause==false and last_render_clock then
        local gap=(render_clock-last_render_clock)*1000
        performance.frame_max_ms=math.max(performance.frame_max_ms,gap)
        if gap>25 then performance.frames_over25ms=performance.frames_over25ms+1 end
        if gap>50 then performance.frames_over50ms=performance.frames_over50ms+1 end
    end
    last_render_clock=render_clock
    render_ticks=render_ticks+1
    refresh_control(now())
    if active and now()>=next_write then
        next_write=now()+(play_mode and .05 or .1)
        ui_pause=attempt('pause_getter',read_pause)
        if now()>=until_clock or (not play_mode and os.time()-started_wall>605) then active=false;stop_reason='duration_limit' end
        publish()
    end
end)
