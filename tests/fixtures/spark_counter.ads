--  SPARK contracts: SPARK_Mode, Abstract_State, Initializes, Global, Depends, Pre, Post,
--  'Old, 'Result, Contract_Cases, a ghost function and a quantified expression.
package Spark_Counter
  with SPARK_Mode,
       Abstract_State => State,
       Initializes    => State
is
   Max : constant := 1_000;

   subtype Count_Type is Natural range 0 .. Max;

   type Sample_Array is array (Positive range <>) of Count_Type;

   function Value return Count_Type
     with Global => (Input => State);

   function Is_Full return Boolean is (Value = Max)
     with Ghost, Global => (Input => State);

   procedure Increment
     with Global  => (In_Out => State),
          Depends => (State => State),
          Pre     => Value < Max,
          Post    => Value = Value'Old + 1;

   procedure Add (Amount : Count_Type)
     with Global         => (In_Out => State),
          Depends        => (State =>+ Amount),
          Contract_Cases =>
            (Value + Amount <= Max => Value = Value'Old + Amount,
             others                => Value = Max);

   procedure Reset
     with Global => (Output => State),
          Post   => Value = 0;

   function All_Below (Samples : Sample_Array; Limit : Count_Type) return Boolean
     with Global => null,
          Post   => All_Below'Result =
                      (for all I in Samples'Range => Samples (I) < Limit);

end Spark_Counter;
