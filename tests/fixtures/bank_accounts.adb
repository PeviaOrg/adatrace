--  Package body: subprogram bodies, raise, exception handler, slices and aggregates.
package body Bank_Accounts is

   procedure Open (A : out Account; Owner : String; Initial : Money := 0.0) is
      Last : constant Natural := Natural'Min (Owner'Length, Max_Name);
   begin
      A := (Owner_Name => (others => ' '), Name_Last => Last, Current => Initial);
      A.Owner_Name (1 .. Last) := Owner (Owner'First .. Owner'First + Last - 1);
   end Open;

   procedure Deposit (A : in out Account; Amount : Money) is
   begin
      A.Current := A.Current + Amount;
   end Deposit;

   procedure Withdraw (A : in out Account; Amount : Money) is
   begin
      if A.Current - Amount < -Overdraft_Limit then
         raise Insufficient_Funds with "withdrawal exceeds overdraft limit";
      end if;
      A.Current := A.Current - Amount;
   exception
      when Constraint_Error =>
         raise Insufficient_Funds;
   end Withdraw;

   function Balance (A : Account) return Money is (A.Current);

   function Owner_Of (A : Account) return String is
   begin
      return A.Owner_Name (1 .. A.Name_Last);
   end Owner_Of;

end Bank_Accounts;
