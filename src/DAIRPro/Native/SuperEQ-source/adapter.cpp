// Standalone adapter for LGPL-2.1 SuperEQ, Naoki Shibata and Peter Pawlowski.
// Original algorithm and headers from official foo_dsp_eq.zip, not modified.
#include <vector>
#include <algorithm>
#include <cmath>
#include <cstring>
#include <new>
#include <cstdio>
#include <cstdlib>
using t_size = size_t;
using audio_sample = float;
#define NOVTABLE
namespace pfc {
template<class T> class array_t {
    std::vector<T> data;
public:
    void set_size(size_t n) { data.resize(n); }
    void grow_size(size_t n) { if(data.size()<n) data.resize(n); }
    size_t get_size() const { return data.size(); }
    void fill_null() { std::fill(data.begin(),data.end(), T{}); }
    T* get_ptr() { return data.data(); }
    T& operator[](size_t i) { return data[i]; }
};
}
#include "eq_paramlist.h"
#include "eq_supereq.h"
#define API extern "C" __declspec(dllexport)
API int se_abi_version() { return 1; }
API void* se_create(int rate, const double* gain_db) {
    if(!gain_db || rate<8000 || rate>384000) return nullptr;
    try {
        double bc[18];
        for(int i=0;i<18;i++) {
            if(!std::isfinite(gain_db[i]) || std::abs(gain_db[i])>36) return nullptr;
            bc[i]=std::pow(10.,gain_db[i]/20.);
        }
        auto p = new supereq<float>();
        try { paramlist params; p->equ_makeTable(bc,&params,rate); }
        catch(...) { delete p; throw; }
        return p;
    } catch(...) { return nullptr; }
}
API void se_destroy(void* p) { delete static_cast<supereq<float>*>(p); }
// Output buffer must be at least input frames + 8192; blocks can be short.
API int se_process(void* p, float* input, int frames, float* output, int capacity) {
    if(!p || !input || !output || frames<0 || frames>1048576 || capacity<frames+8192) return -1;
    try {
        auto q=static_cast<supereq<float>*>(p);
        q->write_samples(input,frames);
        int n=0;
        auto r=q->get_output(&n);
        if(n>capacity) return -1;
        if(n>0) std::memcpy(output,r,n*sizeof(float));
        return n;
    } catch(...) { return -1; }
}

