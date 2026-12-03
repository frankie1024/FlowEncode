def _flowencode_load_video(path):
    import vapoursynth as vs

    def load_indexer(name):
        import vssource
        return getattr(vssource, name)().source(path, bits=None)

    loaders = (
        ('lsmas.LWLibavSource', lambda: vs.core.lsmas.LWLibavSource(source=path)),
        ('vssource.LSMAS', lambda: load_indexer('LSMAS')),
        ('ffms2.Source', lambda: vs.core.ffms2.Source(source=path)),
        ('vssource.FFMS2', lambda: load_indexer('FFMS2')),
        ('vssource.BestSource', lambda: load_indexer('BestSource')),
        ('bs.VideoSource', lambda: vs.core.bs.VideoSource(source=path)),
    )
    errors = []
    for name, load in loaders:
        try:
            clip = load()
            if not isinstance(clip, vs.VideoNode) or clip.num_frames < 1:
                raise RuntimeError('no video frames')
            clip.get_frame(0)
            return clip
        except Exception as error:
            errors.append(f'{name}: {error}')
    detail = '; '.join(errors)
    raise RuntimeError(f'Failed to open video source {path}: {detail}')
