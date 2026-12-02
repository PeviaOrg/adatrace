--  Ada 2005+ identifiers outside ASCII (RM 2.3), plus non-BMP characters in a string and a comment.
--  Exercises UTF-16 columns and UTF-8 byte offsets in the JSON AST: é is 2 bytes, Ω 2, 😀 4 (2 UTF-16 units).
with Ada.Text_IO;

procedure Unicode_Identifiers is
   Größe    : constant Natural := 42;
   Ωμέγα    : Integer := Größe;
   Café_Bar : constant String := "😀 crème brûlée";  --  emoji: two UTF-16 code units

   function Doppelt (Wert : Integer) return Integer is (Wert * 2);
begin
   Ωμέγα := Doppelt (Ωμέγα);
   Ada.Text_IO.Put_Line (Café_Bar & Integer'Image (Ωμέγα));
end Unicode_Identifiers;
