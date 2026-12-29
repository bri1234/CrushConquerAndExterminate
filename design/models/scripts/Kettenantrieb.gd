extends Node
## Attach as a child of a tracked GLB and call bind_vehicle(vehicle) once.
## Speeds are signed multiples of one complete circuit per animation duration.
const MODES = [Vector2(1,1),Vector2(-1,-1),Vector2(.35,1),Vector2(1,.35),Vector2(-1,1),Vector2(1,-1)]
const TITLES = ["Vorwärts", "Rückwärts", "Linkskurve", "Rechtskurve", "Auf der Stelle links", "Auf der Stelle rechts"]
var phase := Vector2.ZERO
var speed := Vector2.ONE
var accessory_time := 0.0
var turret_locked := false

# Plasmapanzer. Use the independent accessory track without seeking either belt.
func set_turret_angle(degrees: float):
    if not clip:return
    turret_locked=true
    accessory_time=fposmod(degrees,360.)*clip.length/360.
    apply_pose()

func resume_turret():
    turret_locked=false

func get_turret_angle() -> float:
    return accessory_time*360./clip.length if clip else 0.

var clip: Animation
var channels := []
var bands := []

func bind_vehicle(vehicle: Node3D):
    var player: AnimationPlayer = vehicle.find_child("AnimationPlayer",true,false)
    player.pause()
    clip=player.get_animation(player.get_animation_list()[0])
    var root=player.get_node(player.root_node)
    channels.clear()
    bands.clear()
    for i in clip.get_track_count():
        var path=clip.track_get_path(i)
        var mesh=root.get_node(NodePath(path.get_concatenated_names()))
        var key=str(mesh.name)
        var side=0 if "_L_" in key else (1 if "_R_" in key else -1)
        channels.append([mesh,side,i,clip.track_get_type(i)])
    for side in 2:
        var belt=vehicle.find_child("Belt_L" if side==0 else "Belt_R",true,false)
        if belt:
            # One private offset per side. All three packed textures stay shared.
            var mat=belt.mesh.surface_get_material(0).duplicate()
            mat.texture_repeat=true
            belt.set_surface_override_material(0,mat)
            bands.append(mat)
    apply_pose()

func set_speeds(left: float,right: float):
    speed=Vector2(left,right)

func apply_pose():
    for ch in channels:
        var t=accessory_time if ch[1]<0 else phase[ch[1]]
        if ch[3]==Animation.TYPE_POSITION_3D:
            ch[0].position=clip.position_track_interpolate(ch[2],t)
        elif ch[3]==Animation.TYPE_ROTATION_3D:
            ch[0].quaternion=clip.rotation_track_interpolate(ch[2],t)
    for side in bands.size():
        bands[side].uv1_offset=Vector3(-phase[side]/clip.length,0,0)

func advance_drive(delta: float):
    for side in 2:
        phase[side]=fposmod(phase[side]+delta*speed[side],clip.length)
    if not turret_locked:accessory_time=fposmod(accessory_time+delta,clip.length)
    apply_pose()

func _process(delta):
    if clip:advance_drive(delta)
