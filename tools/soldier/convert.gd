# Turns "Soldier" by doctortex (CC BY 4.0, https://skfb.ly/6CXJ9) into game/assets/characters/soldier.glb.
# Put Soldier12.fbx and textures/ next to this script in an empty folder with an empty project.godot, then:
#   godot --headless --path DIR --import
#   godot --headless --path DIR -s convert.gd -- ABSOLUTE/OUT/soldier.glb
# Changes: 1024 px JPEG textures, eyelashes and animation dropped, uniform UVs replaced for the game's camo shader,
extends SceneTree

const TEXTURES := {"Bodymat": "Body", "Glovemat": "Glove", "Shoesmat": "Shoes", "Eyewearmat": "Eyewear", "Hatmat": "Hat"}
var mats := {}

func _init():
	var root: Node = load("res://Soldier12.fbx").instantiate()
	for n in root.find_children("*", "AnimationPlayer", true, false):
		n.free()
	for n in root.find_children("*", "MeshInstance3D", true, false):
		if n.name == "default":
			n.free()
			continue
		n.mesh = rebuild(n.mesh, n.name == "Tops" or n.name == "Bottoms")
	var doc := GLTFDocument.new()
	doc.image_format = "JPEG"
	doc.lossy_quality = 0.85
	var state := GLTFState.new()
	var err := doc.append_from_scene(root, state)
	if err == OK:
		err = doc.write_to_filesystem(state, OS.get_cmdline_user_args()[0])
	print("written, error ", err)
	quit()

func rebuild(src: Mesh, cloth: bool) -> ArrayMesh:
	var out := ArrayMesh.new()
	for s in src.get_surface_count():
		var a := src.surface_get_arrays(s)
		a[Mesh.ARRAY_TANGENT] = null
		var name := src.surface_get_material(s).resource_name
		if cloth:
			# The game's fabric shader reads the rest position from UV (x, 1 - y) and UV2.x (z).
			var uv := PackedVector2Array()
			var uv2 := PackedVector2Array()
			for v: Vector3 in a[Mesh.ARRAY_VERTEX]:
				uv.append(Vector2(v.x, 1.0 - v.y))
				uv2.append(Vector2(v.z, 0))
			a[Mesh.ARRAY_TEX_UV] = uv
			a[Mesh.ARRAY_TEX_UV2] = uv2
		out.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, a)
		out.surface_set_material(s, material(name))
	return out

func material(name: String) -> StandardMaterial3D:
	if not mats.has(name):
		var m := StandardMaterial3D.new()
		m.resource_name = name
		m.roughness = 0.75
		if TEXTURES.has(name):
			m.albedo_texture = texture(TEXTURES[name] + "_Diffuse")
			m.normal_enabled = true
			m.normal_texture = texture(TEXTURES[name] + "_Normal")
		mats[name] = m
	return mats[name]

func texture(file: String) -> ImageTexture:
	var img := Image.load_from_file("res://textures/Soldier12_%s.png" % file)
	if img.get_width() > 1024:
		img.resize(1024, 1024, Image.INTERPOLATE_LANCZOS)
	return ImageTexture.create_from_image(img)
