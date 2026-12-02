--  Types: enumerations, subtypes, records, variant records, tagged types, arrays and access types.
package Shapes is

   type Color is (Red, Green, Blue, Yellow);
   for Color use (Red => 1, Green => 2, Blue => 4, Yellow => 8);

   subtype Primary is Color range Red .. Blue;

   type Kind is (Circle, Rectangle);

   type Coordinate is range -10_000 .. 10_000;

   type Point is record
      X, Y : Coordinate := 0;
   end record;

   type Shape (K : Kind := Circle) is record
      Origin : Point;
      Fill   : Color := Red;
      case K is
         when Circle =>
            Radius : Natural;
         when Rectangle =>
            Width, Height : Natural;
      end case;
   end record;

   type Shape_Array is array (Positive range <>) of Shape;

   type Grid is array (1 .. 3, 1 .. 3) of Color;

   type Shape_Access is access all Shape;

   type Figure is tagged record
      Name : String (1 .. 8);
   end record;

   function Area (F : Figure) return Float;

   type Labelled_Figure is new Figure with record
      Label_Color : Color;
   end record;

   overriding function Area (F : Labelled_Figure) return Float;

   Origin : constant Point := (X => 0, Y => 0);

end Shapes;
