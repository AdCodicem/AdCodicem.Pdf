// GS1's Barcode Syntax Engine as a referee: what it makes of what a scanner read.
//
// Run inside the GS1 referee container (Gs1RefereeContainer.cs), read by Gs1Referee.cs. Nothing here is the library's code.
//
//     node gs1_referee.mjs SCAN...    each a symbology identifier and an element string, as a scanner sends them, in hexadecimal. The answer is a
//                                     JSON array: for each, its text with the AIs in parentheses; or what the engine refuses it for.

import { GS1encoder } from "gs1encoder";

const engine = await GS1encoder.create();
const answers = process.argv.slice(2).map((scan) => {
  try {
    engine.scanData = Buffer.from(scan, "hex").toString("latin1");
    return { text: engine.aiDataStr, error: null };
  } catch (error) {
    return { text: null, error: error.message };
  }
});
process.stdout.write(JSON.stringify(answers));
