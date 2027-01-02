extends SceneTree
## Stills of Architect's furnishings in Delver, and of the models that were slimmed, with the draw calls of each view.
## Needs a window: godot --path . --resolution 1280x720 -s tests/prop_shots.gd -- <folder> [folder of the repository that has the files]

func _initialize() -> void:
	var a := OS.get_cmdline_user_args()
	var files := a[1] if a.size() > 1 else ProjectSettings.globalize_path("res://")
	var world := Node3D.new()
	root.add_child(world)
	var env := WorldEnvironment.new()
	env.environment = Environment.new()
	env.environment.background_mode = Environment.BG_COLOR
	env.environment.background_color = Color("9fb4c4")
	env.environment.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.environment.ambient_light_color = Color.WHITE
	env.environment.ambient_light_energy = 0.45
	env.environment.tonemap_mode = Environment.TONE_MAPPER_AGX
	world.add_child(env)
	var sun := DirectionalLight3D.new()
	sun.rotation_degrees = Vector3(-50, 30, 0)
	sun.shadow_enabled = true
	world.add_child(sun)
	var eye := Camera3D.new()
	world.add_child(eye)
	for shot: Array in [
			["furnishings", files.path_join("tests/furnishings.building.json"), Vector3(0, 15, 30), Vector3(0, 0, 3), 50.0],
			["yard-house", "res://demo/buildings/parkour-yard.building.json", Vector3(-24.1, 2.2, 7.0), Vector3(-22.6, 0.9, 11.5), 80.0],
			["slimmed", "", Vector3(4.5, 3.0, 7.5), Vector3(0.3, 1.0, 0), 42.0]]:
		var stand: Node3D
		if shot[1] != "":
			stand = load("res://addons/building_module/Building.cs").new()
			world.add_child(stand)
			stand.Load(shot[1])
		else:
			stand = Node3D.new()
			world.add_child(stand)
			for of: Array in [["res://addons/steam_wagon/models/steam-wagon.glb", -2.2, 0.0, 1.0], ["res://addons/steam_motorcycle/models/motorcycle.glb", 1.2, 0.0, 1.0], ["res://demo/models/cat-head.glb", 3.0, 1.0, 2.5]]:
				var model: Node3D = load(of[0]).instantiate()
				stand.add_child(model)
				model.position = Vector3(of[1], of[2], 0)
				model.scale = Vector3.ONE * of[3]
				model.rotation.y = PI * 0.85 if of[1] < 2.5 else 0.6
		var middle := Vector3.ZERO
		if shot[0] == "yard-house":      # file metres to the building's
			middle = Vector3(-0.9625, 0, -21.75)
		eye.fov = shot[4]
		eye.look_at_from_position(shot[2] + middle, shot[3] + middle)
		for i in 8:
			await process_frame
		print("SHOT %s: %d draw calls, %d triangles" % [shot[0], RenderingServer.get_rendering_info(RenderingServer.RENDERING_INFO_TOTAL_DRAW_CALLS_IN_FRAME), RenderingServer.get_rendering_info(RenderingServer.RENDERING_INFO_TOTAL_PRIMITIVES_IN_FRAME)])
		var copies := 0
		for many: MultiMeshInstance3D in stand.find_children("*", "MultiMeshInstance3D", true, false):
			copies += many.multimesh.instance_count
		print("     %d copies in %d MultiMeshes" % [copies, stand.find_children("*", "MultiMeshInstance3D", true, false).size()])
		root.get_texture().get_image().save_png(a[0].path_join(shot[0] + ".png"))
		stand.queue_free()
		await process_frame
	quit()
