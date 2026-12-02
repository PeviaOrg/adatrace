--  Generic package: formal type, formal object, formal subprogram with default, generic function.
generic
   type Element is private;
   Capacity : Positive := 100;
   with function Image (E : Element) return String is <>;
package Generic_Stacks is

   type Stack is private;

   Stack_Full, Stack_Empty : exception;

   procedure Push (S : in out Stack; E : Element);
   procedure Pop (S : in out Stack; E : out Element);
   function Is_Empty (S : Stack) return Boolean;
   function Size (S : Stack) return Natural;

   generic
      with procedure Visit (E : Element);
   procedure Iterate (S : Stack);

private

   type Element_Array is array (1 .. Capacity) of Element;

   type Stack is record
      Items : Element_Array;
      Top   : Natural := 0;
   end record;

end Generic_Stacks;
