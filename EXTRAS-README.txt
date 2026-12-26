================================================================================
EXTRAS-README: CodeBrix.WebcamV2
Samples, tools and other content in this repository that is not part of a NuGet
package
================================================================================

This repository ships no sample applications, demos or command-line tools. The
projects under src/ are packable; everything else exists only to test or
document them and is not included in any package.

For runnable, compilable usage of the libraries, read the test projects: the
"WORKING EXAMPLES ON GITHUB" section of each AGENT-README.txt maps feature areas
to the test files that exercise them.


TEST PROJECTS
=============
    tests/CodeBrix.WebcamV2.Tests/
    tests/CodeBrix.WebcamV2.Audio.Tests/

xUnit v3; run them as described in MAINTAINER-README.txt (TESTING). Most tests
use a simulated camera. The few that need a real one are skipped unless an
environment variable names the camera to use.
