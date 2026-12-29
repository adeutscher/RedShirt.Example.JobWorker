# NuGet Packaging

This page describes notes on how projects within this template could be split into separate NuGet packages for
standardization. This template does not publish NuGet packages and has no plans to. Making a downstream fork of this
repository that relies instead on in-house NuGet packages carved off of the template is an exercise for the adaptor.

## Carving Job Worker Projects

The main point of a NuGet package is to standardize and distribute logic as a library.

This Job Worker template already:

* Partitions code off into subprojects
* Shares some projects 1-to-1 with its API example sibling
  at [RedShirt.Example.Api](https://github.com/adeutscher/RedShirt.Example.Api) (different namespaces aside)
* Lays groundwork so that ideally a developer never has to touch certain projects after running the initialization
  script

If you are using these templates multiple times over as part of a larger effort it makes sense to consider standardizing
that logic across instances.

This template's main reasons for not using separate NuGet packages are convenience, transparency, and development
convenience with one repo. That thinking doesn't necessarily hold up in an applied project that might not need to be
transparent with the public and might involve keeping multiple repos up to standard.

### Pros and Cons

Pros of carving off logic:

* Direct worker codebase is smaller.
* Prevents code drift.
* Easier to identify that multiple workers are up to standard.

Cons of carving off logic:

* Need to also have a repository set up to publish NuGets to.
* Extra development steps of updating a library repository and publishing a NuGet.
* Potentially introducing package conflicts. I've particularly noticed this when dealing with AWSSDK projects, which
  have a secondary dependency on `AWSSDK.Core`. For example, using a NuGet with implementation shortcuts for S3 for a
  project that already used other AWS elements made partitioning more trouble than it was worth because of `AWSSDK.Core`
  upgrade conflicts.

### NuGet Candidates

If you wanted to carve off logic into NuGets, then I would suggest:

* Common projects
    * Such as:
        * `Common.Distributed` (Redis)
        * Secret Managers
        * HTTP connectors (at the very least `Connectors.Common.Http`)
    * Many of these projects are also used by
      the [API template](https://github.com/adeutscher/RedShirt.Example.Api).
* Job sources, with a few warnings:
    * Definitions for key structures like `IJobSource` are stored in `Core`. The `Core` project has not been structured
      with packaging in mind, so that would need some review to check if you'd want to package the entire thing in a
      NuGet or carve off specifically what a job source needs.
    * Many job sources rely on having a secret manager defined, making that a secondary dependency that could conflict
      in some way and cause the same headaches that I described above.

### Conclusion

At the end of the day, you'll need to weigh the standardization potential of packaging versus the speed of just
copy-pasting common code and correcting namespaces (especially if the common code is well-abstracted and partitioned off
already).
