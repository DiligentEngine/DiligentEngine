// The handle aliases, global so every file sees them, as the Beef's typealiases were visible
// across its namespace. A project that speaks these names LINKS this file rather than copying it,
// the way the RHI's backends link its own.

// A joint the world made: stale once destroyed, so a kept copy never names the next joint in its
// slot.
global using JointId = Diligent.Core.Handle<Diligent.Physics.JointTag>;

// A character controller the world made: stale once destroyed, as a joint's.
global using CharacterId = Diligent.Core.Handle<Diligent.Physics.CharacterTag>;

// A shape a world prepared once from a cooked shape's data (IPhysicsWorld.CreateShape), for any
// number of bodies to use: stale once destroyed, as a joint's.
global using ShapeHandle = Diligent.Core.Handle<Diligent.Physics.ShapeTag>;
