#if DAIRPRO_CUSTOM_PERSONAL_WAVE
global using WaveEngine = DAIRPro.PersonalWaveAdapter;
#elif DAIRPRO_PRIVATE
global using WaveEngine = DAIRPro.MeritWave;
#elif DAIRPRO_UNOFFICIAL
global using WaveEngine = DAIRPro.DiscogsWave;
#else
global using WaveEngine = DAIRPro.VibeWave;
#endif
