# Standalone_Autoplanner_Demo

Simplified demonstration for launching the automated planning script with RapidPlan
from the command line. This code can be freely copied and/or modified.

The script takes in patient id as an argument. If none is given it asks user to 
type in one. The script opens the first course and first CT-image that includes 
the string "CT_". This script uses hardcoded target name "PTV_High". Next the 
script gives available linac options and asks which one to use and generates 
one 6XFFF arc. The jaws are roughly fit to the target structure and prescription 
set to 20 x 3 Gy. The script shows available RapidPlan models and asks which one 
to use. Preset optimizatino goals are used if none is selected.

Written by Antti Aula and works in ESAPI v18.1. This script is based on the code 
presented by Matthew Schmidt during the Varian EC301EU course.

This code is not intended for clinical use.

BUG: You need to press enter twice after the script is done to return to command 
prompt. I am too lazy to figure out why as this is a demo.
