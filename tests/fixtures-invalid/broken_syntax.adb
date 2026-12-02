--  Deliberately broken Ada. tools/parse-stats must report ERROR nodes here and must not crash.
--  Kept outside tests/fixtures because every file there must parse cleanly.
procedure Broken_Syntax is
   X : Integer := ;
begin
   if X > then
      X := X + + ;
   end loop;
   Call (1, , 3;
end Broken_Syntax
