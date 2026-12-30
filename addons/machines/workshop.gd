## Machines that make something: millstone, saw bench, press and mixer. A job takes a
## number of turns of the shaft, so a machine that stands still costs one comparison a
## frame. While goods move (Play, or a game), a machine that a belt, pipe or pump joins
## takes what a job needs from its stores, and hands on what it made. Any other works for
## show. No scene nodes.
class_name Workshop

const Kind := RotationParts.Kind
## Turns of the shaft one job takes.
const TURNS := {Kind.MILLSTONE: 1.0, Kind.SAWMILL: 2.0, Kind.PRESS: 3.0, Kind.MIXER: 4.0}
## What one job takes and what it makes, in cubic metres: a belt load of each.
const RECIPES := {
	Kind.MILLSTONE: {takes = {"grain": Conveyors.PARCEL}, makes = "flour"},
	Kind.SAWMILL: {takes = {"timber": Conveyors.PARCEL}, makes = "plank"},
	Kind.PRESS: {takes = {"ore": Conveyors.PARCEL}, makes = "plate"},
	Kind.MIXER: {takes = {"flour": Conveyors.PARCEL, "water": Conveyors.PARCEL}, makes = "dough"},
}


class Job:
	var id: int
	var shape: RotationParts.Shape
	var rotor: int
	## Jobs finished since the machine was placed or loaded, and how far the next one is (0 to 1).
	var done := 0
	var part := 0.0
	var joined := false  ## to a belt, pipe or pump
	var real := false  ## works on goods, not for show
	var loaded := false  ## has taken what the job needs
	var seen := 0.0  ## turns made at the last look

	func has_work() -> bool:
		return loaded or not real


var jobs: Array[Job] = []
var _turning: RotationSim
var _flow: FlowSim


## previous: from before an edit, whose jobs carry on.
func _init(turning: RotationSim, flow: FlowSim = null, belts: Conveyors = null, previous: Workshop = null) -> void:
	_turning = turning
	_flow = flow
	var before := {}
	if previous != null:
		for job in previous.jobs:
			before[job.id] = job
	for i in turning.ids.size():
		var kind := turning.shapes[i].kind
		if not TURNS.has(kind):
			continue
		var job := Job.new()
		job.id = turning.ids[i]
		job.shape = turning.shapes[i]
		job.rotor = turning.first[i]
		job.joined = flow != null and flow.is_joined(job.id, belts)
		job.seen = turning.turns(job.id)
		var was: Job = before.get(job.id)
		if was != null and was.shape.kind == kind:
			job.done = was.done
			job.part = was.part
			job.real = was.real
			job.loaded = was.loaded
		else:
			job.done = floori(job.seen / TURNS[kind])
			job.part = job.seen / TURNS[kind] - job.done
		jobs.append(job)


## Call after the RotationSim's update. Returns the jobs that finished something.
func update() -> Array[Job]:
	var finished: Array[Job] = []
	for job in jobs:
		var real := job.joined and _flow.running
		if real != job.real:
			job.real = real
			job.loaded = false
			job.part = 0
		if _turning.rpm[job.rotor] == 0:
			continue
		var now := _turning.turns(job.id)
		var step: float = (now - job.seen) / TURNS[job.shape.kind]
		job.seen = now
		if real and not job.loaded and not _load(job):
			continue
		job.part += step
		if job.part < 1:
			continue
		if real and not _hand_on(job):
			job.part = 1
			continue
		job.done += 1
		job.part -= floorf(job.part)
		finished.append(job)
		if real and not _load(job):
			job.part = 0
	return finished


## The first thing a job lacks, or "".
func _lacks(job: Job) -> String:
	var takes: Dictionary = RECIPES[job.shape.kind].takes
	for kind: String in takes:
		if not _flow.intake(job.id).any(func(v: Vessel) -> bool: return v.kind == kind and v.volume >= takes[kind] - 1e-6):
			return kind
	return ""


func _load(job: Job) -> bool:
	job.loaded = _lacks(job) == ""
	if job.loaded:
		var takes: Dictionary = RECIPES[job.shape.kind].takes
		for vessel in _flow.intake(job.id):
			if takes.has(vessel.kind):
				vessel.take(takes[vessel.kind])
		_flow.wake()
	return job.loaded


## False when there is no room for what the job made: as much as it took.
func _hand_on(job: Job) -> bool:
	var amount := 0.0
	for part: float in RECIPES[job.shape.kind].takes.values():
		amount += part
	var out := _flow.output(job.id)
	if out.room() < amount - 1e-6:
		return false
	out.put(RECIPES[job.shape.kind].makes, amount)
	job.loaded = false
	_flow.wake()
	return true


## What a machine waits for, for the hint bar.
func describe(id: int) -> String:
	for job in jobs:
		if job.id == id and job.real:
			if job.loaded:
				return "Its output is full." if job.part >= 1 else ""
			var lacks := _lacks(job)
			return "Waits for %s." % FlowSim.KINDS[lacks].name if lacks != "" else ""
	return ""
