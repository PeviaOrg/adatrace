--  Generic package body, including the body of a nested generic procedure.
package body Generic_Stacks is

   procedure Push (S : in out Stack; E : Element) is
   begin
      if S.Top = Capacity then
         raise Stack_Full with "stack full while pushing " & Image (E);
      end if;
      S.Top := S.Top + 1;
      S.Items (S.Top) := E;
   end Push;

   procedure Pop (S : in out Stack; E : out Element) is
   begin
      if Is_Empty (S) then
         raise Stack_Empty;
      end if;
      E := S.Items (S.Top);
      S.Top := S.Top - 1;
   end Pop;

   function Is_Empty (S : Stack) return Boolean is (S.Top = 0);

   function Size (S : Stack) return Natural is (S.Top);

   procedure Iterate (S : Stack) is
   begin
      for I in 1 .. S.Top loop
         Visit (S.Items (I));
      end loop;
   end Iterate;

end Generic_Stacks;
