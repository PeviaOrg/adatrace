--  Windows (CRLF) line endings. .gitattributes marks this file -text so the bytes survive checkout
--  on every OS; ada-astgen must keep LF-based line numbers and exact byte offsets.
package body Crlf_Line_Endings is

   function Twice (X : Integer) return Integer is
   begin
      return X * 2;  --  trailing comment before CR LF
   end Twice;

   procedure Reset (Value : out Integer) is
   begin
      Value := 0;
   end Reset;

end Crlf_Line_Endings;
