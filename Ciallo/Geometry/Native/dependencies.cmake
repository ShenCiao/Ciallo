set(CIALLO_HEADER_CACHE "${CMAKE_BINARY_DIR}/headers" CACHE PATH "Pinned native dependency downloads and headers")

function(fetch_headers name root archive url hash)
  set(dir "${CIALLO_HEADER_CACHE}/${hash}")
  if(NOT EXISTS "${dir}/ready")
    file(MAKE_DIRECTORY "${dir}")
    file(DOWNLOAD "${url}" "${dir}/${archive}" EXPECTED_HASH SHA256=${hash} TLS_VERIFY ON)
    file(ARCHIVE_EXTRACT INPUT "${dir}/${archive}" DESTINATION "${dir}" ${ARGN})
    file(TOUCH "${dir}/ready")
  endif()
  set(${name}_SOURCE_DIR "${dir}/${root}" PARENT_SCOPE)
endfunction()

fetch_headers(cgal_headers CGAL-6.1 CGAL-6.1-library.tar.xz
  https://github.com/CGAL/cgal/releases/download/v6.1/CGAL-6.1-library.tar.xz
  ef4861f1a55417d1e884306c9408ff64fdf39362a38443f17885c55f7f19278a)
fetch_headers(boost_headers boost_1_83_0 boost_1_83_0.tar.bz2
  https://archives.boost.io/release/1.83.0/source/boost_1_83_0.tar.bz2
  6478edfe2f3305127cffe8caf73ea0176c53769f4bf1585be237eb30798c3b8e
  PATTERNS boost_1_83_0/boost boost_1_83_0/LICENSE_1_0.txt)
