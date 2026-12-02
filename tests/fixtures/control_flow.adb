--  Statements: if/elsif/else, case, plain/while/for loops, exit when, named loops, blocks, handlers.
with Shapes; use Shapes;

procedure Control_Flow is
   Total : Integer := 0;
   C     : Color := Green;
   Data  : constant array (1 .. 5) of Integer := (3, 1, 4, 1, 5);
begin
   if Total > 10 then
      Total := 10;
   elsif Total < 0 then
      Total := 0;
   else
      Total := Total + 1;
   end if;

   case C is
      when Red | Yellow =>
         Total := Total + 1;
      when Green .. Blue =>
         Total := Total + Color'Pos (C);
   end case;

   case Total is
      when 0 => null;
      when 1 .. 9 => Total := Total * 2;
      when others => Total := 0;
   end case;

   loop
      Total := Total + 1;
      exit when Total >= 20;
   end loop;

   while Total > 0 loop
      Total := Total - 3;
   end loop;

   for I in reverse Data'Range loop
      Total := Total + Data (I);
   end loop;

   for Value of Data loop
      Total := Total + Value;
   end loop;

   Outer :
   for I in 1 .. 3 loop
      for J in 1 .. 3 loop
         exit Outer when I * J > 4;
         Total := Total + I * J;
      end loop;
   end loop Outer;

   Guarded :
   declare
      Divisor : Integer := Total - Total;
   begin
      Total := Total / Divisor;
   exception
      when Constraint_Error =>
         Total := Integer'Last;
      when others =>
         raise;
   end Guarded;

   C := Color'Succ (C);
end Control_Flow;
