--  Main procedure: context clauses, a nested procedure, locals and a generic instantiation.
with Ada.Text_IO;
with Generic_Stacks;

procedure Hello is
   package Integer_Stacks is new Generic_Stacks
     (Element => Integer, Capacity => 16, Image => Integer'Image);

   Greeting : constant String := "Hello, Ada";
   Count    : Natural := 0;
   Numbers  : Integer_Stacks.Stack;

   procedure Say (Text : String; Times : Positive := 1) is
   begin
      for I in 1 .. Times loop
         Ada.Text_IO.Put_Line (Text);
         Count := Count + 1;
      end loop;
   end Say;

begin
   Say (Greeting);
   Say (Text => "again", Times => 2);
   Integer_Stacks.Push (Numbers, Count);
   Ada.Text_IO.Put_Line ("Said" & Natural'Image (Count) & " lines");
end Hello;
