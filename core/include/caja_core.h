#ifndef CAJA_CORE_H
#define CAJA_CORE_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

uint32_t caja_abi_version(void);
/* UTF-8, NUL terminated. Result is read-only and owned by the caller. */
const char *caja_schedule(const char *input);
/* Pass the original result pointer once. NULL is allowed. */
void caja_free(char *result);

#ifdef __cplusplus
}
#endif

#endif
