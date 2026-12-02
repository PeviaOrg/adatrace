--  SPARK body: Refined_State, Refined_Global, Refined_Post, loop invariant and loop variant.
package body Spark_Counter
  with SPARK_Mode,
       Refined_State => (State => Current)
is
   Current : Count_Type := 0;

   function Value return Count_Type is (Current)
     with Refined_Global => (Input => Current);

   procedure Increment
     with Refined_Global => (In_Out => Current),
          Refined_Post   => Current = Current'Old + 1
   is
   begin
      Current := Current + 1;
   end Increment;

   procedure Add (Amount : Count_Type)
     with Refined_Global => (In_Out => Current)
   is
   begin
      Current := Count_Type'Min (Current + Amount, Max);
   end Add;

   procedure Reset
     with Refined_Global => (Output => Current)
   is
   begin
      Current := 0;
   end Reset;

   function All_Below (Samples : Sample_Array; Limit : Count_Type) return Boolean is
   begin
      for I in Samples'Range loop
         pragma Loop_Invariant
           (for all J in Samples'First .. I - 1 => Samples (J) < Limit);
         pragma Loop_Variant (Increases => I);
         if Samples (I) >= Limit then
            return False;
         end if;
      end loop;
      return True;
   end All_Below;

end Spark_Counter;
