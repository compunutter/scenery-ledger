Find GSX profile now opens the flightsim.to search that actually works (`search?q=icao&sub_cat=gsx-pro`).

Official and Streamed filters were empty because MSFS 2024 keeps built-in airports in `Official2024` and `StreamedPackages`, often several folders down and sometimes without a manifest. Those are scanned now, including a `Content.xml` that sits in the Xbox user folder. The region list is rebuilt without clearing the dropdown, which was stopping it from opening.
