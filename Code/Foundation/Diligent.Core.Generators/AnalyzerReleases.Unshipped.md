; The rules the engine's generators report, which Roslyn's own analyzers insist are tracked:
; a rule that appears or changes severity without a line here is a silent change to what the
; build refuses.

### New Rules

Rule ID | Category               | Severity | Notes
--------|------------------------|----------|-------------------------------------------------
DLG0001 | Diligent.Serialization | Error    | A [Serialized] type must be partial
DLG0002 | Diligent.Serialization | Error    | A base's private field cannot be serialized
DLG0003 | Diligent.Serialization | Warning  | An auto-property on a serialized type is not stored
DLG0004 | Diligent.Serialization | Warning  | A serialized value type cannot be registered by id
DLG0005 | Diligent.Serialization | Error    | A serializable registry must be partial
DLG0006 | Diligent.Reflection    | Error    | A reflect catalog must be partial
DLG0007 | Diligent.GUI           | Error    | A [GuiReflect] type must be partial
DLG0009 | Diligent.Reflection    | Warning  | A type holding references cannot be walked
DLG0010 | Diligent.Behavior      | Error    | A behaviour property's type is not one a property holds
DLG0011 | Diligent.Behavior      | Error    | A behaviour property's field cannot be reached
DLG0012 | Diligent.Behavior      | Error    | Two behaviour properties of a class have one name
DLG0013 | Diligent.Reflection    | Warning  | A type read by its accessors cannot be named
DLG1001 | Diligent.Performance  | Warning  | A no-alloc body allocates
DLG1002 | Diligent.Correctness   | Error    | A method that may write is called on a read-only reference
