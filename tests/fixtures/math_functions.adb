--  Functions: recursion, expression functions, out parameters, operators, named association.
procedure Math_Functions is

   function Factorial (N : Natural) return Positive is
   begin
      if N = 0 then
         return 1;
      else
         return N * Factorial (N - 1);
      end if;
   end Factorial;

   function Square (X : Integer) return Integer is (X * X);

   function Max (A, B : Integer) return Integer is
     (if A > B then A else B);

   function "+" (Left, Right : Boolean) return Boolean is (Left or else Right);

   procedure Divide (Dividend, Divisor : Integer; Quotient, Remainder : out Integer) is
   begin
      Quotient  := Dividend / Divisor;
      Remainder := Dividend rem Divisor;
   end Divide;

   Q, R   : Integer;
   Result : Integer;
   Flag   : Boolean;

begin
   Result := Factorial (5) + Square (X => 3) - Max (2, 7) ** 2;
   Divide (Dividend => 17, Divisor => 5, Quotient => Q, Remainder => R);
   Flag := True + False;
   Result := abs (Result mod 7) + Q + R;
   pragma Assert (Flag and then Result >= 0);
end Math_Functions;
