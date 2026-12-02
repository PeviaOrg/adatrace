--  Package specification: private type, constants, subprogram declarations, exception.
package Bank_Accounts is

   type Money is delta 0.01 digits 12;

   type Account is private;

   Insufficient_Funds : exception;

   Overdraft_Limit : constant Money := 100.00;

   procedure Open (A : out Account; Owner : String; Initial : Money := 0.0);

   procedure Deposit (A : in out Account; Amount : Money)
     with Pre => Amount > 0.0;

   procedure Withdraw (A : in out Account; Amount : Money);

   function Balance (A : Account) return Money;

   function Owner_Of (A : Account) return String;

private

   Max_Name : constant := 40;

   type Account is record
      Owner_Name : String (1 .. Max_Name) := (others => ' ');
      Name_Last  : Natural range 0 .. Max_Name := 0;
      Current    : Money := 0.0;
   end record;

end Bank_Accounts;
