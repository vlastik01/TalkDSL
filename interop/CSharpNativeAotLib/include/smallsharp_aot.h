#ifndef SMALLSHARP_AOT_H
#define SMALLSHARP_AOT_H

#ifdef __cplusplus
extern "C" {
#endif

double ss_calculate_tax(double amount, double tax_rate);
const char* ss_sha256_hex(const char* utf8_input);
void ss_free_string(const char* ptr);

#ifdef __cplusplus
}
#endif

#endif
